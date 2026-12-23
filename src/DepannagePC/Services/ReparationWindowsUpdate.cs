using System.IO;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>
/// Remet Windows Update en état : lève les blocages posés par un « optimiseur », puis vide ses dossiers
/// de travail selon la procédure de Microsoft (learn.microsoft.com, « Additional resources for Windows
/// Update »). Une vraie recherche vérifie le résultat.
/// </summary>
public static class ReparationWindowsUpdate
{
    private const string Module = "Réparation";
    private const string CleServices = @"SYSTEM\CurrentControlSet\Services\";
    private const string CleStrategies = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    private const string Ancien = ".dpc-ancien";
    private const int Desactive = 4;

    /// <summary>Démarrage normal de chaque service sur Windows 10 et 11 (2 automatique, 3 à la demande).</summary>
    private static readonly (string Nom, string Role, int Demarrage)[] Services =
    {
        ("wuauserv", "Windows Update", 3),
        ("bits", "transfert en arrière-plan", 3),
        ("cryptsvc", "services de chiffrement", 2),
        ("UsoSvc", "planification des mises à jour", 2),
        ("DoSvc", "optimisation des téléchargements", 2),
        ("TrustedInstaller", "installation des composants de Windows", 3),
    };

    /// <summary>Services arrêtés pendant la remise à zéro. L'ordre compte : le planificateur relancerait Windows Update.</summary>
    private static readonly string[] AArreter = { "UsoSvc", "wuauserv", "bits", "cryptsvc" };

    private static readonly (string Cle, string Nom, string Effet)[] Strategies =
    {
        (CleStrategies + @"\AU", "NoAutoUpdate", "mises à jour automatiques désactivées"),
        (CleStrategies + @"\AU", "UseWUServer", "recherche redirigée vers un serveur d'entreprise"),
        (CleStrategies, "DisableWindowsUpdateAccess", "accès à Windows Update interdit"),
        (CleStrategies, "SetDisableUXWUAccess", "page Windows Update masquée"),
        (CleStrategies, "DoNotConnectToWindowsUpdateInternetLocations", "connexion aux serveurs de Microsoft interdite"),
    };

    /// <summary>Liste blanche pour l'annulation (voir <see cref="Historique"/>).</summary>
    public static bool EstOperationConnue(RegistryHive ruche, string cle, string nom) => ruche == RegistryHive.LocalMachine &&
        (Services.Any(s => Egal(cle, CleServices + s.Nom) && Egal(nom, "Start")) || Strategies.Any(s => Egal(cle, s.Cle) && Egal(nom, s.Nom)));

    private static bool Egal(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    // ---------- Blocages ----------

    /// <summary>Ce qui empêche Windows Update de fonctionner, en clair. Lecture seule.</summary>
    public static List<string> ListerBlocages() =>
        ServicesDesactives().Select(s => $"service désactivé : {s.Role}").Concat(StrategiesActives().Select(s => s.Effet)).ToList();

    private static List<(string Nom, string Role, int Demarrage)> ServicesDesactives() =>
        Services.Where(s => LireEntier(CleServices + s.Nom, "Start") == Desactive).ToList();

    private static List<(string Cle, string Nom, string Effet)> StrategiesActives() =>
        Strategies.Where(s => LireEntier(s.Cle, s.Nom) is not (null or 0)).ToList();

    private static int? LireEntier(string cle, string nom)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey(cle);
        return k?.GetValue(nom) as int?;
    }

    private static async Task LeverBlocagesAsync()
    {
        var groupe = "windowsupdate:" + Guid.NewGuid().ToString("N")[..8];
        foreach (var s in ServicesDesactives())
        {
            Historique.ModifierValeurRegistre(Module, $"Service réactivé : {s.Role}", RegistryHive.LocalMachine,
                CleServices + s.Nom, "Start", s.Demarrage, RegistryValueKind.DWord, groupe);
            // Le registre n'est relu qu'au démarrage du PC : sc prévient Windows tout de suite.
            await SystemeAsync("sc.exe", $"config {s.Nom} start= {(s.Demarrage == 2 ? "auto" : "demand")}");
        }
        foreach (var s in StrategiesActives())
            Historique.SupprimerValeurRegistre(Module, $"Blocage de Windows Update retiré : {s.Effet}", RegistryHive.LocalMachine, s.Cle, s.Nom, groupe);
    }

    // ---------- Réparation ----------

    /// <summary>Répare et renvoie le bilan à afficher. Lève une exception, message clair à l'appui, si la réparation échoue.</summary>
    public static async Task<string> ReparerAsync(Action<string> dire)
    {
        // Vider les dossiers pendant qu'une mise à jour attend le redémarrage la casserait.
        if (await Task.Run(MisesAJourWindows.RedemarrageEnAttente))
            throw new InvalidOperationException("Windows attend un redémarrage pour terminer une mise à jour. Redémarrez le PC, puis relancez la réparation.");
        if (StrategiesActives().Count > 0 && await Task.Run(Organisation.GereCePc)) throw new InvalidOperationException(Organisation.Refus);
        Historique.VerifierDisponible();

        var blocages = ListerBlocages();
        foreach (var b in blocages) dire("Blocage levé : " + b);
        await LeverBlocagesAsync();

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var dossiers = new[]
        {
            Path.Combine(windows, @"SoftwareDistribution\DataStore"),
            Path.Combine(windows, @"SoftwareDistribution\Download"),
            Path.Combine(Environment.SystemDirectory, "catroot2"),
        };
        try
        {
            foreach (var d in dossiers) await Task.Run(() => Effacer(d + Ancien));   // restes d'une réparation interrompue
            await EcarterAsync(dossiers, dire);
        }
        finally
        {
            dire("Redémarrage des services...");
            foreach (var s in AArreter.Reverse()) await SystemeAsync("sc.exe", "start " + s);
        }

        dire("Vérification : recherche de mises à jour (une à deux minutes)...");
        try { await MisesAJourWindows.ChercherAsync(); }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("Les services et les dossiers de Windows Update ont été remis à zéro, mais la recherche échoue encore. " +
                                                "Redémarrez le PC, lancez « Tout réparer », puis réessayez.\n" + ex.Message, ex);
        }
        // Les anciens dossiers ne servent plus : Windows vient d'en recréer qui fonctionnent.
        foreach (var d in dossiers) await Task.Run(() => Effacer(d + Ancien));
        return "Windows Update fonctionne : la recherche de mises à jour a réussi." +
               (blocages.Count > 0 ? $" {blocages.Count} blocage(s) levé(s), annulable(s) depuis l'Historique." : "");
    }

    /// <summary>Renomme les dossiers, ou aucun : si l'un résiste, les précédents reprennent leur nom.</summary>
    private static async Task EcarterAsync(IEnumerable<string> dossiers, Action<string> dire)
    {
        var ecartes = new List<string>();
        try
        {
            foreach (var d in dossiers.Where(Directory.Exists))
            {
                dire("Remise à zéro de " + d);
                for (var essai = 1; ; essai++)
                {
                    // Windows relance ces services tout seul : ils sont arrêtés de nouveau avant chaque essai.
                    foreach (var s in AArreter) await SystemeAsync("net.exe", $"stop {s} /y");
                    try { Directory.Move(d, d + Ancien); break; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && essai < 5) { await Task.Delay(1000); }
                }
                ecartes.Add(d);
            }
        }
        catch (Exception ex)
        {
            foreach (var d in ecartes)
                if (!Directory.Exists(d)) Directory.Move(d + Ancien, d);
            throw new InvalidOperationException("Un dossier de Windows Update est utilisé par un autre programme. Redémarrez le PC, puis relancez la réparation.", ex);
        }
    }

    private static void Effacer(string dossier)
    {
        try { if (Directory.Exists(dossier)) Directory.Delete(dossier, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Journal.Ecrire($"{dossier} n'a pas pu être effacé : {ex.Message}"); }
    }

    private static Task<int> SystemeAsync(string programme, string arguments) => ExecuteurCommande.ExecuterAsync(
        Path.Combine(Environment.SystemDirectory, programme), arguments, ExecuteurCommande.EncodageOem, _ => { }, CancellationToken.None);
}
