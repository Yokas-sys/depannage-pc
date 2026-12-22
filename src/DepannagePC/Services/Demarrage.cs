using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DepannagePC.Services;

public enum Classement { Facultatif, Recommande, Prudence, Protege }

public sealed class EntreeDemarrage
{
    public required string Nom { get; init; }
    public required string Commande { get; init; }
    public required string Emplacement { get; init; }
    public bool Active { get; set; }
    public string Etat => Active ? "Activé" : "Désactivé";
    public Classement Classement { get; set; }
    public string Conseil => Classement switch
    {
        Classement.Protege => "À conserver (système, sécurité ou matériel)",
        Classement.Recommande => "Non essentiel, peut être désactivé",
        Classement.Prudence => "À conserver sauf besoin précis",
        _ => "Facultatif",
    };
    /// <summary>Appli du Microsoft Store : l'interrupteur est un nombre, pas les octets de StartupApproved.</summary>
    public bool EstTacheStore { get; init; }
    public bool Modifiable => Classement != Classement.Protege;

    public required RegistryHive RucheApprouve { get; init; }
    public required string CleApprouve { get; init; }
    public required string NomApprouve { get; init; }
}

/// <summary>
/// Programmes lancés au démarrage. La désactivation utilise le même mécanisme que le
/// Gestionnaire des tâches (clés StartupApproved, ou état de la tâche pour une appli du Store) : rien n'est supprimé, tout est réversible.
/// </summary>
public static class Demarrage
{
    private const string Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approuve = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<EntreeDemarrage> Lister()
    {
        var liste = new List<EntreeDemarrage>();
        // Le compte de la session, même si l'appli a été élevée avec un autre compte admin.
        var sid = Utilisateur.Sid + "\\";
        LireRegistre(liste, RegistryHive.Users, sid + Run, "Registre (utilisateur)", sid + Approuve + "Run");
        LireRegistre(liste, RegistryHive.LocalMachine, Run, "Registre (tous, 64 bits)", Approuve + "Run");
        LireRegistre(liste, RegistryHive.LocalMachine, Run32, "Registre (tous, 32 bits)", Approuve + "Run32");
        LireDossier(liste, Utilisateur.DossierDemarrage(), "Dossier Démarrage (utilisateur)", RegistryHive.Users, sid);
        LireDossier(liste, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
            "Dossier Démarrage (tous)", RegistryHive.LocalMachine, "");
        foreach (var e in liste) e.Classement = Classer(e);
        LireStore(liste);
        return liste.OrderBy(e => e.Classement == Classement.Recommande ? 0 : 1)
            .ThenBy(e => e.Nom, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static RegistryKey Base(RegistryHive ruche) => RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);

    private static void LireRegistre(List<EntreeDemarrage> liste, RegistryHive ruche, string chemin,
        string emplacement, string cleApprouve)
    {
        using var racine = Base(ruche);
        using var cle = racine.OpenSubKey(chemin);
        if (cle is null) return;
        foreach (var nom in cle.GetValueNames().Where(n => n.Length > 0))
        {
            liste.Add(new EntreeDemarrage
            {
                Nom = nom,
                Commande = cle.GetValue(nom)?.ToString() ?? "",
                Emplacement = emplacement,
                Active = EstActive(ruche, cleApprouve, nom),
                RucheApprouve = ruche,
                CleApprouve = cleApprouve,
                NomApprouve = nom,
            });
        }
    }

    private static void LireDossier(List<EntreeDemarrage> liste, string dossier, string emplacement, RegistryHive ruche, string prefixe)
    {
        if (string.IsNullOrEmpty(dossier) || !Directory.Exists(dossier)) return;
        foreach (var fichier in Directory.EnumerateFiles(dossier))
        {
            var nomFichier = Path.GetFileName(fichier);
            if (nomFichier.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            liste.Add(new EntreeDemarrage
            {
                Nom = Path.GetFileNameWithoutExtension(fichier),
                Commande = fichier,
                Emplacement = emplacement,
                Active = EstActive(ruche, prefixe + Approuve + "StartupFolder", nomFichier),
                RucheApprouve = ruche,
                CleApprouve = prefixe + Approuve + "StartupFolder",
                NomApprouve = nomFichier,
            });
        }
    }

    /// <summary>
    /// Applis du Microsoft Store (Teams, Spotify, WhatsApp...) : absentes des clés Run, elles ont leur
    /// propre interrupteur, celui que montre aussi le Gestionnaire des tâches.
    /// </summary>
    private static void LireStore(List<EntreeDemarrage> liste)
    {
        var racineStore = Utilisateur.Sid + "_Classes" + TachesStore;
        using var racine = Base(RegistryHive.Users);
        using var applis = racine.OpenSubKey(racineStore);
        foreach (var famille in applis?.GetSubKeyNames() ?? Array.Empty<string>())
        {
            using var appli = applis!.OpenSubKey(famille);
            foreach (var tache in appli?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var cle = appli!.OpenSubKey(tache);
                if (cle?.GetValue(EtatStore) is not int etat || etat is < 0 or > 4) continue;
                var nom = famille.Split('_')[0];
                liste.Add(new EntreeDemarrage
                {
                    Nom = NomAppli(nom),
                    Commande = $"{nom} ({tache})",
                    Emplacement = "Application du Store",
                    Active = etat is StoreActive or StoreImposee,
                    EstTacheStore = true,
                    // 3 et 4 : décidé par une stratégie d'entreprise, Windows ignorerait notre choix.
                    Classement = etat is 3 or StoreImposee ? Classement.Protege : Classer(nom, ""),
                    RucheApprouve = RegistryHive.Users,
                    CleApprouve = $@"{racineStore}\{famille}\{tache}",
                    NomApprouve = EtatStore,
                });
            }
        }
    }

    private const string TachesStore = @"\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
    private const string EtatStore = "State";
    /// <summary>Valeurs de Windows : 0 éteinte, 1 éteinte par l'utilisateur, 2 allumée, 3 et 4 imposées.</summary>
    private const int StoreEteinte = 1, StoreActive = 2, StoreImposee = 4;

    /// <summary>Nom du catalogue de débloat, sinon la fin du nom technique (« SpotifyAB.SpotifyMusic »).</summary>
    private static string NomAppli(string id) =>
        Debloat.ApplisDuCatalogue.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Nom ?? id[(id.LastIndexOf('.') + 1)..];

    /// <summary>Vrai pour le seul réglage qu'on modifie chez une appli du Store (sert à valider l'historique).</summary>
    public static bool EstTacheStore(string cle, string nom)
    {
        var debut = cle.IndexOf('\\');
        return debut > 0 && nom == EtatStore && cle[..debut].EndsWith("_Classes", StringComparison.OrdinalIgnoreCase)
            && cle[debut..].StartsWith(TachesStore + "\\", StringComparison.OrdinalIgnoreCase)
            && cle[(debut + TachesStore.Length + 1)..].Split('\\') is { Length: 2 } morceaux && morceaux.All(m => m.Length > 0);
    }

    /// <summary>Premier octet pair (02, 06) = activé, impair (03, 07) = désactivé. Absent = activé.</summary>
    private static bool EstActive(RegistryHive ruche, string cleApprouve, string nom)
    {
        using var racine = Base(ruche);
        using var cle = racine.OpenSubKey(cleApprouve);
        return cle?.GetValue(nom) is not byte[] { Length: > 0 } octets || (octets[0] & 1) == 0;
    }

    public static void DefinirEtat(EntreeDemarrage entree, bool activer)
    {
        if (entree.Active == activer) return;
        if (!activer && entree.Classement == Classement.Protege)
            throw new InvalidOperationException("Ce programme est protégé : il sert au système, à la sécurité ou au matériel.");

        if (entree.EstTacheStore)
        {
            Historique.ModifierValeurRegistre("Démarrage", Description(entree, activer),
                entree.RucheApprouve, entree.CleApprouve, EtatStore, activer ? StoreActive : StoreEteinte, RegistryValueKind.DWord);
            entree.Active = activer;
            return;
        }

        var octets = new byte[12];
        if (activer)
        {
            octets[0] = 0x02;
        }
        else
        {
            octets[0] = 0x03;
            BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(octets, 4);
        }

        Historique.ModifierValeurRegistre("Démarrage", Description(entree, activer),
            entree.RucheApprouve, entree.CleApprouve, entree.NomApprouve, octets, RegistryValueKind.Binary);
        entree.Active = activer;
    }

    private static string Description(EntreeDemarrage entree, bool activer) =>
        $"{(activer ? "Réactivé" : "Désactivé")} au démarrage : {entree.Nom}";

    /// <summary>Vrai pour les seules clés que l'écran Démarrage modifie (sert à valider l'historique).</summary>
    public static bool EstCleApprouve(string cle) =>
        new[] { "Run", "Run32", "StartupFolder" }.Any(f => string.Equals(cle, Approuve + f, StringComparison.OrdinalIgnoreCase));

    // ---------- Classement ----------
    // Correspondance sur le nom et la commande, en minuscules.

    private static readonly string[] MotsProteges =
    {
        // Sécurité
        "securityhealth", "windows defender", "msmpeng", "avast", "avgui", "avg antivirus", "avgsvc", "kaspersky", "avp.exe", "bitdefender",
        "eset security", "eset nod32", "egui.exe", "ekrn", "norton", "mcafee", "malwarebytes", "sophos", "trend micro", "f-secure", "webroot", "g data",
        // Son
        "realtek", "rtkaud", "rthdvcpl", "waves", "maxxaudio", "nahimic", "dolby", "dtsapo", "dts audio", "sonic studio", "conexant",
        // Pilotes graphiques et puces
        "igfx", "intel graphics", "nvidia", "nvcpl", "nvbackend", "radeon", "amd ", "amdrsserv", "atiedu",
        // Clavier, souris, pavé tactile, stylet
        "synaptics", "syntp", "elantech", "etdctrl", "alps", "logioptions", "logi options", "setpoint", "wacom",
        "razer synapse", "corsair", "steelseries", "hotkey", "fnhotkey", "ctfmon",
        // Constructeurs (touches de fonction, gestion d'énergie, refroidissement)
        "lenovo vantage", "asus", "armoury", "hp hotkey", "dell ", "dellsupport", "msi center", "acer quick", "power manager",
        // Divers système
        "bluetooth", "btvstack", "iastor", "rapid storage", "thunderbolt",
    };

    private static readonly string[] MotsPrudence =
    {
        "onedrive", "dropbox", "google drive", "googledrivefs", "icloud", "backup", "sauvegarde",
        "vpn", "keepass", "bitwarden", "1password", "dashlane", "teamviewer", "anydesk", "printer", "imprimante",
        "teams", "msteams", "outlook", "yourphone", "crossdevice",
    };

    private static readonly string[] MotsRecommandes =
    {
        "spotify", "discord", "steam", "epicgames", "epic games", "battle.net", "ubisoft", "uplay", "origin.exe",
        "ea desktop", "eadesktop", "skype", "zoom", "slack", "whatsapp", "telegram",
        "ccxprocess", "adobe creative cloud", "adobegcclient", "acrotray", "itunes", "ituneshelper",
        "microsoftedgeautolaunch", "cortana", "copilot", "gamingapp", "opera browser assistant", "utorrent", "bittorrent", "qbittorrent", "ccleaner",
        "googleupdate", "brave", "vivaldi", "gog galaxy", "riot client", "overwolf", "wallpaper engine", "quicktime",
        "java update", "jusched", "cyberlink", "nero", "wondershare",
    };

    private static Classement Classer(EntreeDemarrage e) => Classer(e.Nom, e.Commande);

    internal static Classement Classer(string nom, string commande)
    {
        // Sans le nom du compte : chez une personne nommée Nero, tout serait pris pour le graveur Nero.
        var texte = Regex.Replace((nom + " " + commande).ToLowerInvariant(), @"\\users\\[^\\]+", "");
        if (MotsProteges.Any(texte.Contains)) return Classement.Protege;
        if (MotsPrudence.Any(texte.Contains)) return Classement.Prudence;
        if (MotsRecommandes.Any(texte.Contains)) return Classement.Recommande;
        return Classement.Facultatif;
    }
}
