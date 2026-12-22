using System.Globalization;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>Ce que l'appli conseille pour un programme. L'ordre est celui de l'affichage.</summary>
public enum Avis { Retirer, Antivirus, Verifier, Aucun, Garder }

public sealed class ProgrammeInstalle
{
    public required string Nom { get; init; }
    public string Editeur { get; init; } = "";
    public string Version { get; init; } = "";
    /// <summary>Taille annoncée par l'installeur, en Mo ; null quand il ne la donne pas.</summary>
    public double? TailleMo { get; init; }
    public DateTime? InstalleLe { get; init; }
    /// <summary>Page web de l'éditeur, pour réinstaller.</summary>
    public string? Site { get; init; }
    public Avis Avis { get; init; }
    public string Raison { get; init; } = "";

    public string AvisTexte => Avis switch
    {
        Avis.Retirer => "À retirer",
        Avis.Antivirus => "Payé ou pas ?",
        Avis.Verifier => "À vérifier",
        Avis.Garder => "À garder",
        _ => "",
    };
    public string TailleTexte => TailleMo is not { } t ? "" : t >= 1000 ? $"{t / 1000:0.0} Go" : $"{t:0} Mo";
    public string DateTexte => InstalleLe?.ToString("dd/MM/yyyy") ?? "";
}

/// <summary>
/// Programmes classiques installés sur le PC (la liste de « Programmes et fonctionnalités »), avec un
/// avis sur ceux qui posent souvent problème. Lecture seule. Les applis du Microsoft Store sont
/// traitées par l'écran Alléger Windows.
/// </summary>
public static class ProgrammesInstalles
{
    private const string Cle = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string Cle32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

    public static List<ProgrammeInstalle> Lister()
    {
        var liste = new List<ProgrammeInstalle>();
        Lire(liste, RegistryHive.LocalMachine, Cle);
        Lire(liste, RegistryHive.LocalMachine, Cle32);
        Lire(liste, RegistryHive.Users, Utilisateur.Sid + "\\" + Cle);
        // Certains installeurs s'inscrivent à deux endroits.
        return liste.DistinctBy(p => (p.Nom.ToLowerInvariant(), p.Version))
            .OrderBy(p => p.Avis).ThenBy(p => p.Nom, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void Lire(List<ProgrammeInstalle> liste, RegistryHive ruche, string chemin)
    {
        using var racine = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);
        using var cle = racine.OpenSubKey(chemin);
        foreach (var id in cle?.GetSubKeyNames() ?? Array.Empty<string>())
        {
            try
            {
                using var k = cle!.OpenSubKey(id);
                if (k is not null && Interpreter(n => k.GetValue(n)) is { } p) liste.Add(p);
            }
            catch (System.Security.SecurityException) { /* clé verrouillée par un antivirus */ }
        }
    }

    /// <summary>Null pour ce que Windows cache aussi : composants internes, mises à jour, restes sans désinstalleur.</summary>
    internal static ProgrammeInstalle? Interpreter(Func<string, object?> valeur)
    {
        string Texte(string nom) => (valeur(nom) as string)?.Trim() ?? "";
        var nom = Texte("DisplayName");
        if (nom.Length == 0 || valeur("SystemComponent") is 1 || Texte("ParentKeyName").Length > 0 || Texte("UninstallString").Length == 0) return null;
        var (avis, raison) = Evaluer(nom);
        return new()
        {
            Nom = nom,
            Editeur = Texte("Publisher"),
            Version = Texte("DisplayVersion"),
            TailleMo = valeur("EstimatedSize") is int ko and > 0 ? ko / 1024.0 : null,
            InstalleLe = DateTime.TryParseExact(Texte("InstallDate"), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
            Site = Liens.AdresseWeb(Texte("URLInfoAbout")) ?? Liens.AdresseWeb(Texte("HelpLink")),
            Avis = avis,
            Raison = raison,
        };
    }

    // ---------- Avis ----------
    // Le premier groupe qui correspond l'emporte. Les noms sont cherchés en mots entiers.

    private static readonly (Avis Avis, string Raison, string[] Noms)[] Groupes =
    {
        (Avis.Garder, "D'autres programmes ou le matériel en ont besoin.", new[]
        {
            "microsoft visual c++", "microsoft .net", "microsoft windows desktop runtime", "webview2", "microsoft edge", "directx",
            "nvidia", "amd software", "amd chipset", "intel", "realtek", "synaptics", "pawnio", "microsoft update health tools", "skype for business",
        }),
        (Avis.Retirer, "Souvent installé avec un autre logiciel, sans que la personne l'ait voulu.", new[]
        {
            "web companion", "webdiscover", "onelaunch", "wave browser", "pc app store", "ask toolbar", "babylon toolbar", "segurazo", "santivirus",
            "bytefence", "mcafee security scan", "mcafee webadvisor", "opera browser assistant",
        }),
        (Avis.Retirer, "Ces logiciels qui promettent d'accélérer le PC ou de mettre à jour ses pilotes créent souvent plus de problèmes qu'ils n'en règlent.", new[]
        {
            "driver booster", "driver easy", "driverupdate", "slimdrivers", "driver updater", "advanced systemcare", "mycleanpc", "pc accelerate",
            "reimage", "restoro", "outbyte", "pc helpsoft",
        }),
        (Avis.Retirer, "Abandonné par son éditeur : plus aucun correctif de sécurité.", new[]
        {
            "adobe flash player", "adobe shockwave player", "microsoft silverlight", "quicktime", "java 6", "java(tm) 6", "java 7", "skype",
        }),
        (Avis.Antivirus, "À retirer si l'abonnement n'est pas payé : l'antivirus de Windows suffit et pèse moins lourd.", new[]
        {
            "avast", "avg", "avira", "mcafee", "norton", "kaspersky", "bitdefender", "eset", "panda dome", "trend micro", "f-secure", "g data",
            "sophos", "totalav", "360 total security", "webroot", "bullguard", "zonealarm",
        }),
        (Avis.Verifier, "Peut contenir de vieux mails ou des photos : à sauvegarder avant tout retrait.", new[] { "windows live", "windows essentials" }),
        (Avis.Verifier, "Outil de nettoyage : inutile de le laisser installé si personne ne s'en sert.", new[]
        {
            "ccleaner", "iobit", "wise care 365", "glary utilities", "auslogics", "tuneup", "ashampoo winoptimizer",
        }),
    };

    internal static (Avis Avis, string Raison) Evaluer(string nom)
    {
        foreach (var (avis, raison, noms) in Groupes)
            if (noms.Any(n => ContientMot(nom, n))) return (avis, raison);
        return (Avis.Aucun, "");
    }

    /// <summary>« eset » ne doit pas être trouvé dans « Preset », ni « java 7 » dans « Java 71 ».</summary>
    internal static bool ContientMot(string texte, string mot)
    {
        for (var i = 0; (i = texte.IndexOf(mot, i, StringComparison.OrdinalIgnoreCase)) >= 0; i++)
        {
            var fin = i + mot.Length;
            if ((i == 0 || !char.IsLetterOrDigit(texte[i - 1])) && (fin == texte.Length || !char.IsLetterOrDigit(texte[fin]))) return true;
        }
        return false;
    }

    // ---------- Diagnostic ----------

    internal static ResultatDiagnostic Diagnostiquer() => Resumer(Lister());

    internal static ResultatDiagnostic Resumer(IReadOnlyCollection<ProgrammeInstalle> liste)
    {
        var aRetirer = liste.Where(p => p.Avis == Avis.Retirer).Select(p => p.Nom).ToList();
        return aRetirer.Count > 0
            ? new(Niveau.Attention, aRetirer.Count == 1 ? "Un logiciel à retirer" : $"{aRetirer.Count} logiciels à retirer",
                string.Join(", ", aRetirer.Take(5)) + (aRetirer.Count > 5 ? "…" : ".") + " L'écran Logiciels installés explique pourquoi.", "Voir", "logiciels")
            : new(Niveau.Ok, "Pas de logiciel problématique connu", $"{liste.Count} programmes installés. Fais le tri de ceux qui ne servent plus.", "Voir", "logiciels");
    }
}
