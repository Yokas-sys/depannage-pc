using System.Management;

namespace DepannagePC.Services;

public sealed record PeripheriqueEnErreur(string Nom, int Code, string Classe = "", bool Logiciel = false)
{
    /// <summary>Écran, réseau, son ou disque : son absence se remarque. Les périphériques virtuels (VPN...) ne comptent pas.</summary>
    public bool Important => !Logiciel && Classe.ToLowerInvariant() is "display" or "net" or "media" or "diskdrive" or "hdc" or "scsiadapter";
}

/// <summary>Périphériques que Windows signale en erreur (Gestionnaire de périphériques), en lecture seule.</summary>
public static class Pilotes
{
    /// <summary>Rien à réparer : 21 retrait en cours, 22 désactivé volontairement, 45 débranché.</summary>
    private static readonly int[] CodesIgnores = { 0, 21, 22, 45 };

    // Pages d'aide officielles des fabricants. L'adresse vient toujours de cette liste, jamais du PC.
    private static readonly (string Marque, string Nom, string Adresse)[] Fabricants =
    {
        ("dell", "Dell", "https://www.dell.com/support"),
        ("alienware", "Dell", "https://www.dell.com/support"),
        ("hewlett", "HP", "https://support.hp.com"),
        ("hp", "HP", "https://support.hp.com"),
        ("lenovo", "Lenovo", "https://support.lenovo.com"),
        ("asustek", "ASUS", "https://www.asus.com/support/"),
        ("asus", "ASUS", "https://www.asus.com/support/"),
        ("acer", "Acer", "https://www.acer.com/support"),
        ("micro-star", "MSI", "https://www.msi.com/support"),
        ("msi", "MSI", "https://www.msi.com/support"),
        ("gigabyte", "Gigabyte", "https://www.gigabyte.com/Support"),
        ("asrock", "ASRock", "https://www.asrock.com/support/index.asp"),
        ("microsoft surface", "Microsoft Surface", "https://support.microsoft.com/surface"),
    };

    public static List<ResultatDiagnostic> Diagnostiquer()
    {
        var liste = new List<PeripheriqueEnErreur>();
        using (var recherche = new ManagementObjectSearcher(
                   "SELECT Name, DeviceID, PNPClass, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
        using (var trouves = recherche.Get())
            foreach (var p in trouves.Cast<ManagementObject>())
                using (p)
                    liste.Add(new(p["Name"]?.ToString() ?? "Périphérique inconnu", Convert.ToInt32(p["ConfigManagerErrorCode"] ?? 0),
                        p["PNPClass"]?.ToString() ?? "", Virtuel(p["DeviceID"]?.ToString() ?? "")));

        // Carte graphique qui tourne avec le pilote de secours de Windows : aucun code d'erreur, mais tout est lent.
        using (var recherche = new ManagementObjectSearcher(
                   "SELECT DeviceID FROM Win32_PnPEntity WHERE Service = 'BasicDisplay' AND DeviceID LIKE 'PCI%'"))
        using (var trouves = recherche.Get())
            if (trouves.Count > 0) liste.Add(new("Carte graphique", 28, "Display"));

        var (nom, adresse) = ChercherFabricant(MarqueDuPc(), Lire("Win32_BaseBoard"));
        return new() { Evaluer(liste, nom, adresse) };
    }

    private static bool Virtuel(string id) =>
        id.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase) || id.StartsWith("SWD\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>« Microsoft » désigne aussi les machines virtuelles : on ne retient que les Surface.</summary>
    private static string MarqueDuPc()
    {
        using var recherche = new ManagementObjectSearcher("SELECT Model FROM Win32_ComputerSystem");
        using var trouves = recherche.Get();
        var modele = trouves.Cast<ManagementObject>().Select(o => o["Model"]?.ToString()).FirstOrDefault() ?? "";
        return modele.StartsWith("Surface", StringComparison.OrdinalIgnoreCase) ? "Microsoft Surface" : Lire("Win32_ComputerSystem");
    }

    private static string Lire(string classe)
    {
        using var recherche = new ManagementObjectSearcher($"SELECT Manufacturer FROM {classe}");
        using var trouves = recherche.Get();
        return trouves.Cast<ManagementObject>().Select(o => o["Manufacturer"]?.ToString()).FirstOrDefault() ?? "";
    }

    /// <summary>Marque du PC, sinon celle de la carte mère (PC monté).</summary>
    internal static (string? nom, string? adresse) ChercherFabricant(params string[] marques)
    {
        foreach (var marque in marques)
        {
            var debut = marque.Trim();
            foreach (var f in Fabricants)
                if (debut.StartsWith(f.Marque, StringComparison.OrdinalIgnoreCase) &&
                    (debut.Length == f.Marque.Length || !char.IsLetterOrDigit(debut[f.Marque.Length])))
                    return (f.Nom, f.Adresse);
        }
        return (null, null);
    }

    internal static string Expliquer(int code) => code switch
    {
        1 or 18 or 28 => "pilote manquant ou mal installé",
        14 => "redémarrage nécessaire",
        12 => "conflit avec un autre périphérique",
        19 => "réglages endommagés dans le registre",
        32 => "pilote désactivé",
        31 or 37 or 39 => "pilote endommagé ou incompatible",
        43 => "le matériel ou son pilote a signalé une panne",
        48 or 52 => "pilote bloqué par Windows",
        _ => "ne fonctionne pas correctement",
    };

    internal static ResultatDiagnostic Evaluer(IEnumerable<PeripheriqueEnErreur> peripheriques, string? fabricant, string? adresse)
    {
        var erreurs = peripheriques.Where(p => !CodesIgnores.Contains(p.Code)).ToList();
        if (erreurs.Count == 0)
            return new(Niveau.Ok, "Pilotes opérationnels", "Windows ne signale aucun périphérique en erreur.");

        var detail = string.Join(" ; ", erreurs.Take(5).Select(p => $"{p.Nom} : {Expliquer(p.Code)} (code {p.Code})")) +
                     (erreurs.Count > 5 ? $" ; et {erreurs.Count - 5} autre(s)." : ".");
        if (erreurs.All(p => p.Code == 14))
            return new(Niveau.Attention, "Un périphérique attend un redémarrage", detail + " Redémarrez le PC.");
        var important = erreurs.Any(p => p.Important);
        return new(important ? Niveau.Probleme : Niveau.Attention,
            erreurs.Count == 1 ? "Un périphérique ne fonctionne pas correctement" : $"{erreurs.Count} périphériques ne fonctionnent pas correctement",
            detail + (important ? "" : " Si aucun dysfonctionnement n'est constaté, ce n'est pas urgent.") +
            " Essayez d'abord Windows Update (Options avancées, Mises à jour facultatives), puis " +
            (adresse is null ? "le site du fabricant du PC ou de la carte mère." : $"le site officiel {fabricant}.") +
            " Évitez les logiciels d'installation automatique de pilotes.",
            adresse is null ? null : "Site " + fabricant) { Lien = adresse };
    }
}
