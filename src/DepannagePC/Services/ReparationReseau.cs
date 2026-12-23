using System.IO;
using System.Management;

namespace DepannagePC.Services;

/// <summary>Réparations du réseau, de la plus légère à la plus complète.</summary>
public static class ReparationReseau
{
    private static string Systeme(string programme) => Path.Combine(Environment.SystemDirectory, programme);

    /// <summary>Lance un outil réseau de Windows. Renvoie son code et ce qu'il a répondu.</summary>
    private static async Task<(int Code, string Reponse)> ExecuterAsync(string programme, string arguments)
    {
        var lignes = new List<string>();
        var code = await ExecuteurCommande.ExecuterAsync(Systeme(programme), arguments, ExecuteurCommande.EncodageOem,
            l => { lock (lignes) lignes.Add(l); }, CancellationToken.None);
        return (code, string.Join(" ", lignes));
    }

    /// <summary>Comme <see cref="ExecuterAsync"/>, mais un échec lève une exception avec la réponse de Windows.</summary>
    internal static async Task ExigerAsync(string programme, string arguments)
    {
        var (code, reponse) = await ExecuterAsync(programme, arguments);
        if (code != 0) throw new InvalidOperationException($"Windows a refusé le réglage : {reponse} (code {code}).");
    }

    internal static async Task ViderDnsAsync() => await ExecuterAsync("ipconfig.exe", "/flushdns");

    /// <summary>
    /// Oublie les adresses de sites mémorisées et redemande une adresse à la box. Aucun réglage n'est modifié,
    /// et la connexion n'est pas coupée au préalable (« release »), pour ne pas perdre un dépannage à distance.
    /// </summary>
    public static async Task SimpleAsync(Action<string> dire)
    {
        dire("Effacement des adresses de sites mémorisées...");
        await ViderDnsAsync();
        dire("Nouvelle demande d'adresse à la box (jusqu'à une minute)...");
        // Renvoie une erreur dès qu'une seule carte est débranchée : la vérification qui suit fait foi.
        await ExecuterAsync("ipconfig.exe", "/renew");
    }

    /// <summary>
    /// Remet à neuf les composants réseau de Windows (Winsock et TCP/IP), selon la procédure du support de
    /// Microsoft. Les adresses et les DNS saisis à la main sont effacés : un point de restauration est exigé avant.
    /// </summary>
    public static async Task CompleteAsync(Action<string> dire)
    {
        dire("Réinitialisation de Winsock...");
        await ExigerAsync("netsh.exe", "winsock reset");
        dire("Réinitialisation de TCP/IP...");
        // Code 1 fréquent et sans conséquence : Windows protège l'une des clés qu'il devrait réécrire.
        await ExecuterAsync("netsh.exe", "int ip reset");
        await ViderDnsAsync();
    }

    /// <summary>Adresses et DNS saisis à la main, que la réparation complète efface. Affichés avant l'accord.</summary>
    public static List<string> AdressesManuelles()
    {
        var reglages = new List<string>();
        foreach (var c in Interroger(@"root\cimv2", "SELECT Description, SettingID, DHCPEnabled, IPAddress, IPSubnet, DefaultIPGateway FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE"))
            using (c)
            {
                string Liste(string nom) => string.Join(", ", c[nom] as string[] ?? []);
                // Le DNS peut être manuel alors que l'adresse vient de la box : c'est le cas après un choix sur l'écran Réseau.
                var dns = ServeurDns.Manuels((string)c["SettingID"]);
                var manuels = new List<string>();
                if (c["DHCPEnabled"] is false) manuels.Add($"adresse {Liste("IPAddress")}, masque {Liste("IPSubnet")}, passerelle {Liste("DefaultIPGateway")}");
                if (dns.Length > 0) manuels.Add("DNS " + dns);
                if (manuels.Count > 0) reglages.Add($"{c["Description"]} : {string.Join(", ", manuels)}");
            }
        return reglages;
    }

    // ---------- Mise en veille de la carte ----------

    private const string PorteeVeille = @"root\wmi", ClasseVeille = "MSPower_DeviceEnable";

    /// <summary>Cartes réseau physiques que Windows a le droit d'éteindre pour économiser l'énergie.</summary>
    public static List<string> CartesMisesEnVeille() => ParcourirVeille((_, actif) => actif);

    /// <summary>
    /// Interdit à Windows d'éteindre les cartes réseau, cause fréquente de coupures du Wi-Fi. C'est la case
    /// « Autoriser l'ordinateur à éteindre ce périphérique » du Gestionnaire de périphériques.
    /// </summary>
    public static int InterdireVeille()
    {
        Historique.VerifierDisponible();
        var cartes = CartesMisesEnVeille();
        var groupe = "veille:" + Guid.NewGuid().ToString("N")[..8];
        foreach (var carte in cartes)
        {
            ReglerVeille(carte, false);
            Historique.Ajouter(new Changement
            {
                Module = "Réseau", Description = "Mise en veille de la carte réseau désactivée", Type = Historique.TypeVeilleReseau, Groupe = groupe,
                Donnees = { ["carte"] = carte },
            });
        }
        return cartes.Count;
    }

    public static void AnnulerVeille(Changement c)
    {
        var carte = c.Donnees.GetValueOrDefault("carte") ?? "";
        // Seules les cartes réseau présentes sont acceptées : l'historique ne peut pas viser un autre périphérique.
        if (ParcourirVeille((nom, _) => nom == carte).Count == 0)
            throw new InvalidOperationException("Cette carte réseau n'est plus présente : annulation sans objet.");
        ReglerVeille(carte, true);
    }

    private static void ReglerVeille(string carte, bool autorisee)
    {
        foreach (var o in Interroger(PorteeVeille, $"SELECT * FROM {ClasseVeille}"))
            using (o)
                if ((string)o["InstanceName"] == carte)
                {
                    o["Enable"] = autorisee;
                    o.Put();
                }
    }

    private static List<string> ParcourirVeille(Func<string, bool, bool> garder)
    {
        var cartes = new List<string>();
        foreach (var c in Interroger(@"root\cimv2", "SELECT PNPDeviceID FROM Win32_NetworkAdapter WHERE PhysicalAdapter=TRUE"))
            using (c)
                if (c["PNPDeviceID"] is string id && !id.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase)) cartes.Add(id);
        var trouvees = new List<string>();
        try
        {
            foreach (var o in Interroger(PorteeVeille, $"SELECT * FROM {ClasseVeille}"))
                using (o)
                {
                    var nom = o["InstanceName"] as string ?? "";
                    // Windows ajoute « _0 » à l'identifiant du périphérique.
                    if (cartes.Any(id => nom.Equals(id + "_0", StringComparison.OrdinalIgnoreCase)) && garder(nom, o["Enable"] is true)) trouvees.Add(nom);
                }
        }
        catch (ManagementException ex) { Journal.Ecrire("Mise en veille des cartes réseau : " + ex.Message); }   // aucune carte concernée
        return trouvees;
    }

    private static IEnumerable<ManagementObject> Interroger(string portee, string requete)
    {
        using var recherche = new ManagementObjectSearcher(portee, requete);
        using var trouves = recherche.Get();
        foreach (var o in trouves.Cast<ManagementObject>()) yield return o;
    }
}
