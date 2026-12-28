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
    /// <summary>Ce qui justifie l'avis. Sans objet quand il n'y en a pas.</summary>
    public Source Source { get; init; } = Sources.Experience;

    public string AvisTexte => Avis switch
    {
        Avis.Retirer => "À retirer",
        Avis.Antivirus => "Abonnement à vérifier",
        Avis.Verifier => "À vérifier",
        Avis.Garder => "À conserver",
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
        var (avis, raison, source) = Evaluer(nom);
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
            Source = source,
        };
    }

    // ---------- Avis ----------
    // Le premier groupe qui correspond l'emporte. Les noms sont cherchés en mots entiers.

    // « Retirer » exige une source publique qui vise ce logiciel ; sans elle, « Verifier ».

    private const string Indesirable = "Classé « potentiellement indésirable » par Malwarebytes, un éditeur d'antivirus.";
    private const string Abandonne = "Abandonné par son éditeur : il ne reçoit plus de correctifs de sécurité.";

    private static readonly (Avis Avis, string Raison, Source Source, string[] Noms)[] Groupes =
    {
        (Avis.Garder, "D'autres programmes ou le matériel peuvent en avoir besoin.", Sources.Experience, new[]
        {
            "microsoft visual c++", "microsoft .net", "microsoft windows desktop runtime", "webview2", "microsoft edge", "directx",
            "nvidia", "amd software", "amd chipset", "intel", "realtek", "synaptics", "pawnio", "microsoft update health tools", "skype for business",
        }),
        (Avis.Retirer, Indesirable, Sources.AdvancedSystemCare, new[] { "advanced systemcare" }),
        (Avis.Retirer, Indesirable, Sources.DriverBooster, new[] { "driver booster" }),
        (Avis.Retirer, Indesirable, Sources.Wave, new[] { "wave browser" }),
        (Avis.Retirer, Indesirable, Sources.OneLaunch, new[] { "onelaunch" }),
        (Avis.Retirer, "Son éditeur a payé pour clore des accusations de fausses alertes, aux États-Unis.", Sources.Ftc, new[] { "reimage", "restoro" }),
        (Avis.Retirer, Abandonne, Sources.Flash, new[] { "adobe flash player" }),
        (Avis.Retirer, Abandonne, Sources.Silverlight, new[] { "microsoft silverlight" }),
        (Avis.Retirer, Abandonne, Sources.QuickTime, new[] { "quicktime" }),
        (Avis.Retirer, "Version ancienne de Java, qui n'est plus prise en charge.", Sources.Java, new[] { "java 6", "java(tm) 6", "java 7" }),
        (Avis.Retirer, "Service arrêté par Microsoft en mai 2025.", Sources.Skype, new[] { "skype" }),
        (Avis.Verifier, "Souvent installé en même temps qu'un autre logiciel. À retirer si l'utilisateur ne l'a pas choisi.", Sources.Experience, new[]
        {
            "web companion", "webdiscover", "pc app store", "ask toolbar", "babylon toolbar", "segurazo", "santivirus",
            "bytefence", "mcafee security scan", "mcafee webadvisor", "opera browser assistant",
        }),
        (Avis.Verifier, "Outil d'optimisation ou de mise à jour des pilotes, que Windows Update fournit déjà en grande partie. À retirer s'il n'est pas utile.", Sources.Experience, new[]
        {
            "driver easy", "driverupdate", "slimdrivers", "driver updater", "mycleanpc", "pc accelerate", "outbyte", "pc helpsoft",
        }),
        (Avis.Antivirus, "Si l'abonnement n'est pas payé, son retrait est conseillé : l'antivirus de Windows, gratuit, prend le relais.", Sources.Defender, new[]
        {
            "avast", "avg", "avira", "mcafee", "norton", "kaspersky", "bitdefender", "eset", "panda dome", "trend micro", "f-secure", "g data",
            "sophos", "totalav", "360 total security", "webroot", "bullguard", "zonealarm",
        }),
        (Avis.Verifier, "Peut contenir d'anciens e-mails ou des photos : à sauvegarder avant tout retrait.", Sources.Experience, new[] { "windows live", "windows essentials" }),
        (Avis.Verifier, "Ancien lecteur de contenus web. À retirer si aucun logiciel ne l'utilise.", Sources.Experience, new[] { "adobe shockwave player" }),
        (Avis.Verifier, "Outil de nettoyage : à retirer s'il n'est pas utilisé.", Sources.Experience, new[]
        {
            "ccleaner", "iobit", "wise care 365", "glary utilities", "auslogics", "tuneup", "ashampoo winoptimizer",
        }),
    };

    internal static IEnumerable<(Avis Avis, Source Source)> AvisEtSources => Groupes.Select(g => (g.Avis, g.Source));

    internal static (Avis Avis, string Raison, Source Source) Evaluer(string nom)
    {
        foreach (var (avis, raison, source, noms) in Groupes)
            if (noms.Any(n => ContientMot(nom, n))) return (avis, raison, source);
        return (Avis.Aucun, "", Sources.Experience);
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
            : new(Niveau.Ok, "Aucun logiciel signalé comme à retirer", $"{liste.Count} programmes installés" +
                (liste.Count(p => p.Avis == Avis.Verifier) is > 0 and var n ? $", dont {n} à vérifier" : "") + ". Retirez ceux qui ne sont plus utilisés.", "Voir", "logiciels");
    }
}
