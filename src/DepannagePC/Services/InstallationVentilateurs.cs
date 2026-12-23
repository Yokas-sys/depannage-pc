using System.IO;
using System.ServiceProcess;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>Installe et retire le service des ventilateurs. L'installation est notée dans l'Historique et s'annule.</summary>
public static class InstallationVentilateurs
{
    public const string Argument = "--service-ventilateurs";
    private const string Page = "ventilateurs";
    private static readonly TimeSpan Delai = TimeSpan.FromSeconds(30);

    /// <summary>Le service ne peut pas dépendre d'une clé USB : il a sa copie, dans un dossier réservé aux administrateurs.</summary>
    private static string Dossier => ReglagesVentilateurs.Dossier;
    private static string Programme => Path.Combine(Dossier, "DepannagePC.exe");
    /// <summary>L'exe en cours. Modifiable par les tests uniquement.</summary>
    internal static string Source { get; set; } = Environment.ProcessPath ?? "";

    /// <summary>État du service, ou null s'il n'est pas installé.</summary>
    public static ServiceControllerStatus? Etat
    {
        get
        {
            using var service = new ServiceController(ServiceVentilateurs.Nom);
            try { return service.Status; }
            catch (InvalidOperationException) { return null; }
        }
    }

    /// <summary>
    /// Logiciel de réglage des ventilateurs déjà ouvert, ou null. Deux logiciels se contrediraient sans cesse.
    /// </summary>
    public static string? AutreLogiciel() => new (string Processus, string Nom)[]
        {
            ("FanControl", "Fan Control"), ("speedfan", "SpeedFan"), ("AsusFanControlService", "ASUS Fan Control"),
            ("ArgusMonitor", "Argus Monitor"), ("NoteBookFanControl", "NoteBook FanControl"),
        }
        .Where(a =>
        {
            var ouverts = System.Diagnostics.Process.GetProcessesByName(a.Processus);
            foreach (var p in ouverts) p.Dispose();
            return ouverts.Length > 0;
        }).Select(a => a.Nom).FirstOrDefault();

    /// <summary>
    /// Enregistre les courbes, puis installe le service, ou le met à jour s'il vient d'une autre version, et attend
    /// qu'il fonctionne.
    /// </summary>
    public static async Task AppliquerAsync(List<ReglageVentilateur> reglages)
    {
        if (Organisation.GereCePc()) throw new InvalidOperationException(Organisation.Refus);
        Historique.VerifierDisponible();
        var nouveau = Etat is null;
        if (nouveau || !MemeProgramme())
        {
            if (!nouveau) await ArreterAsync();
            Directory.CreateDirectory(Dossier);
            await Task.Run(() => File.Copy(Source, Programme, overwrite: true));
        }
        ReglagesVentilateurs.Enregistrer(reglages);
        if (nouveau)
        {
            await ScAsync($"create {ServiceVentilateurs.Nom} binPath= \"\\\"{Programme}\\\" {Argument}\" start= auto DisplayName= \"DépannagePC - Ventilateurs\"");
            // Noté tout de suite : même si la suite échoue, l'Historique permet de le retirer.
            Historique.Ajouter(new Changement { Module = "Ventilateurs", Description = "Service des ventilateurs installé", Type = Historique.TypeServiceVentilateurs });
            await ScAsync($"description {ServiceVentilateurs.Nom} \"Adapte la vitesse des ventilateurs à la température, selon les réglages de DépannagePC.\"");
            await ScAsync($"failure {ServiceVentilateurs.Nom} reset= 3600 actions= restart/2000/restart/2000/restart/10000");
            await ScAsync($"failureflag {ServiceVentilateurs.Nom} 1");
            // L'exe extrait des bibliothèques à son ouverture. Par défaut, ce serait dans le dossier temporaire de
            // Windows, où un compte ordinaire pourrait déposer un faux fichier.
            using var cle = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + ServiceVentilateurs.Nom, writable: true);
            cle!.SetValue("Environment", new[] { "DOTNET_BUNDLE_EXTRACT_BASE_DIR=" + Path.Combine(Dossier, "Bibliotheques") }, RegistryValueKind.MultiString);
        }
        await Task.Run(() =>
        {
            using var service = new ServiceController(ServiceVentilateurs.Nom);
            if (service.Status is ServiceControllerStatus.Stopped) service.Start();
            Attendre(service, ServiceControllerStatus.Running, "Le service des ventilateurs ne démarre pas. Un antivirus le bloque peut-être.");
        });
    }

    private static bool MemeProgramme()
    {
        if (!File.Exists(Programme)) return false;
        if (string.Equals(Source, Programme, StringComparison.OrdinalIgnoreCase)) return true;
        return new FileInfo(Programme).Length == new FileInfo(Source).Length && Empreinte(Programme).SequenceEqual(Empreinte(Source));

        static byte[] Empreinte(string f)
        {
            using var flux = File.OpenRead(f);
            return System.Security.Cryptography.SHA256.HashData(flux);
        }
    }

    /// <summary>
    /// Arrête le service, qui rend les ventilateurs au BIOS, puis retire tout ce qui a été installé. Appelé par l'Historique.
    /// </summary>
    public static async Task RetirerAsync()
    {
        if (Etat is not null)
        {
            await ArreterAsync();
            await ScAsync("delete " + ServiceVentilateurs.Nom);
        }
        try { if (Directory.Exists(Dossier)) Directory.Delete(Dossier, recursive: true); }
        // Quelques fichiers inutilisés peuvent rester si un antivirus les analyse à cet instant.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Journal.Ecrire($"{Dossier} non effacé : {ex.Message}"); }
    }

    /// <summary>Retire le service en passant par l'Historique, pour que l'installation y apparaisse comme annulée.</summary>
    public static async Task DesactiverAsync()
    {
        if (Historique.Lire().LastOrDefault(c => c.Type == Historique.TypeServiceVentilateurs && !c.Annule) is { } installation)
            await Historique.AnnulerAsync(installation.Id);
        else await RetirerAsync();
    }

    /// <summary>Vrai si le BIOS ne reprendra les ventilateurs qu'au prochain démarrage (service arrêté brutalement).</summary>
    public static bool RedemarrageNecessaire => ServiceVentilateurs.Marque.Presente;

    /// <summary>Signale un service arrêté ou un ventilateur en défaut. Null si le réglage n'est pas utilisé ou si tout va bien.</summary>
    public static ResultatDiagnostic? Diagnostiquer() => Etat is { } etat ? Evaluer(etat == ServiceControllerStatus.Running, ReglagesVentilateurs.LireEtat()?.Alerte) : null;

    internal static ResultatDiagnostic? Evaluer(bool enMarche, string? alerte) => (enMarche, alerte) switch
    {
        (false, _) => new(Niveau.Attention, "Réglage des ventilateurs arrêté", "Le service ne fonctionne pas : les courbes ne sont plus appliquées. Appliquez-les de nouveau, ou rétablissez la gestion d'origine.", "Voir", Page),
        (_, not null) => new(Niveau.Attention, "Ventilateurs à vérifier", alerte, "Voir", Page),
        _ => null,
    };

    private static Task ArreterAsync() => Task.Run(() =>
    {
        using var service = new ServiceController(ServiceVentilateurs.Nom);
        if (service.Status is not (ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)) service.Stop();
        Attendre(service, ServiceControllerStatus.Stopped, "Le service des ventilateurs ne s'arrête pas. Redémarrez le PC, puis réessayez.");
    });

    private static void Attendre(ServiceController service, ServiceControllerStatus etat, string echec)
    {
        try { service.WaitForStatus(etat, Delai); }
        catch (System.ServiceProcess.TimeoutException ex) { throw new InvalidOperationException(echec, ex); }
    }

    private static Task ScAsync(string arguments) => ReparationReseau.ExigerAsync("sc.exe", arguments);
}
