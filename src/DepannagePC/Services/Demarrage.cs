using System.IO;
using Microsoft.Win32;

namespace DepannagePC.Services;

public sealed class EntreeDemarrage
{
    public required string Nom { get; init; }
    public required string Commande { get; init; }
    public required string Emplacement { get; init; }
    public bool Active { get; set; }
    public string Etat => Active ? "Activé" : "Désactivé";

    public required RegistryHive RucheApprouve { get; init; }
    public required string CleApprouve { get; init; }
    public required string NomApprouve { get; init; }
}

/// <summary>
/// Programmes lancés au démarrage. La désactivation utilise le même mécanisme que le
/// Gestionnaire des tâches (clés StartupApproved) : rien n'est supprimé, tout est réversible.
/// </summary>
public static class Demarrage
{
    private const string Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approuve = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<EntreeDemarrage> Lister()
    {
        var liste = new List<EntreeDemarrage>();
        LireRegistre(liste, RegistryHive.CurrentUser, Run, "Registre (utilisateur)", Approuve + "Run");
        LireRegistre(liste, RegistryHive.LocalMachine, Run, "Registre (tous, 64 bits)", Approuve + "Run");
        LireRegistre(liste, RegistryHive.LocalMachine, Run32, "Registre (tous, 32 bits)", Approuve + "Run32");
        LireDossier(liste, Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            "Dossier Démarrage (utilisateur)", RegistryHive.CurrentUser);
        LireDossier(liste, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
            "Dossier Démarrage (tous)", RegistryHive.LocalMachine);
        return liste.OrderBy(e => e.Nom, StringComparer.CurrentCultureIgnoreCase).ToList();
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

    private static void LireDossier(List<EntreeDemarrage> liste, string dossier, string emplacement, RegistryHive ruche)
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
                Active = EstActive(ruche, Approuve + "StartupFolder", nomFichier),
                RucheApprouve = ruche,
                CleApprouve = Approuve + "StartupFolder",
                NomApprouve = nomFichier,
            });
        }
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

        using var racine = Base(entree.RucheApprouve);
        using var cle = racine.CreateSubKey(entree.CleApprouve, writable: true);
        cle.SetValue(entree.NomApprouve, octets, RegistryValueKind.Binary);
        entree.Active = activer;
        Journal.Ecrire($"Démarrage : « {entree.Nom} » ({entree.Emplacement}) {(activer ? "activé" : "désactivé")}");
    }
}
