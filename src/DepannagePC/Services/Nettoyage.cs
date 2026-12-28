using System.IO;
using System.Runtime.InteropServices;

namespace DepannagePC.Services;

/// <summary>Une famille de fichiers inutiles que l'utilisateur peut cocher.</summary>
public sealed class CategorieNettoyage : LigneCochable
{
    public required string Id { get; init; }
    public required string Nom { get; init; }
    public required string CeQueCest { get; init; }
    public required string CeQueCaChange { get; init; }
    /// <summary>Dossiers à vider de leurs vieux fichiers. Vide pour la corbeille, que Windows vide lui-même.</summary>
    public IReadOnlyList<string> Dossiers { get; init; } = Array.Empty<string>();
    /// <summary>Fichier isolé plutôt que dossier (copie mémoire d'un plantage).</summary>
    public string? Fichier { get; init; }
    public long Octets { get; set; }
    public string TailleTexte => Nettoyage.Taille(Octets);
}

/// <summary>
/// Nettoyage des fichiers stagnants. Limité à des dossiers connus et à des fichiers d'au moins deux jours,
/// pour ne pas gêner un programme ouvert ou une installation en cours. Ce qui est supprimé ne revient pas.
/// </summary>
public static class Nettoyage
{
    public const string Corbeille = "corbeille";
    /// <summary>Début de la phrase du bilan, relu pour résumer l'étape.</summary>
    internal const string Note = "Fichiers inutiles supprimés : ";
    private static readonly TimeSpan AgeMinimum = TimeSpan.FromDays(2);

    /// <summary>Les catégories présentes sur ce PC, avec la place qu'elles libéreraient.</summary>
    public static List<CategorieNettoyage> Mesurer()
    {
        var categories = Categories();
        foreach (var c in categories)
            c.Octets = c.Id == Corbeille ? TailleCorbeille()
                : c.Fichier is { } f ? (File.Exists(f) ? new FileInfo(f).Length : 0)
                : c.Dossiers.Sum(d => Anciens(d, DateTime.Now - AgeMinimum).Sum(x => x.Length));
        return categories.Where(c => c.Octets > 0).ToList();
    }

    private static List<CategorieNettoyage> Categories()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var rapports = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER");
        // Le compte de la session, même si l'appli tourne avec un autre compte administrateur.
        var temp = Utilisateur.DossierProfil is { } profil ? Path.Combine(profil, @"AppData\Local\Temp") : Path.GetTempPath();
        var liste = new List<CategorieNettoyage>
        {
            new()
            {
                Id = "temporaires", Nom = "Fichiers temporaires", Selectionne = true,
                CeQueCest = "Fichiers laissés par des installations et des programmes, devenus inutiles. Les fichiers de moins de deux jours sont conservés.",
                CeQueCaChange = "Aucune, hormis l'espace libéré.",
                Dossiers = new[] { temp, Path.Combine(windows, "Temp") },
            },
            new()
            {
                Id = "rapports", Nom = "Anciens rapports d'erreur", Selectionne = true,
                CeQueCest = "Données techniques enregistrées lors du plantage d'un programme, destinées à Microsoft.",
                CeQueCaChange = "Aucune. La liste des plantages du diagnostic est enregistrée séparément.",
                Dossiers = new[] { Path.Combine(rapports, "ReportArchive"), Path.Combine(rapports, "ReportQueue") },
            },
            new()
            {
                Id = "memoire", Nom = "Copie de la mémoire après un écran bleu",
                CeQueCest = "Fichier volumineux créé par Windows lors d'un écran bleu, utile uniquement pour en rechercher la cause.",
                CeQueCaChange = "À conserver si la cause d'un écran bleu est en cours de recherche.",
                Fichier = Path.Combine(windows, "MEMORY.DMP"),
            },
        };
        // Windows ne vide que la corbeille du compte qui exécute l'appli : ce ne serait pas la bonne.
        if (!Utilisateur.EstAutreCompte)
            liste.Add(new()
            {
                Id = Corbeille, Nom = "Corbeille",
                CeQueCest = "Fichiers supprimés par l'utilisateur, encore récupérables.",
                CeQueCaChange = "Ces fichiers ne seront plus récupérables. Demandez l'accord de l'utilisateur au préalable.",
            });
        return liste;
    }

    /// <summary>
    /// Vieux fichiers d'un dossier et de ses sous-dossiers. Les liens ne sont jamais suivis, et le dossier
    /// « .net » est laissé : les applis comme la nôtre y rangent des fichiers dont elles se servent.
    /// </summary>
    internal static IEnumerable<FileInfo> Anciens(string dossier, DateTime limite)
    {
        if (!EstVraiDossier(dossier)) return Enumerable.Empty<FileInfo>();
        var exclu = Path.Combine(dossier, ".net") + "\\";
        return new DirectoryInfo(dossier).EnumerateFiles("*", OptionsLecture)
            .Where(f => f.LastWriteTime < limite && f.CreationTime < limite && !f.FullName.StartsWith(exclu, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly System.IO.EnumerationOptions OptionsLecture = new()
        { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

    private static bool EstVraiDossier(string dossier)
    {
        var d = new DirectoryInfo(dossier);
        return d.Exists && (d.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    /// <summary>Supprime et renvoie la place vraiment libérée. Les fichiers en cours d'utilisation restent.</summary>
    public static long Nettoyer(CategorieNettoyage c)
    {
        long libere;
        if (c.Id == Corbeille)
        {
            libere = TailleCorbeille();
            var code = SHEmptyRecycleBin(IntPtr.Zero, null, SansQuestion);
            if (code != 0) throw new InvalidOperationException($"Windows n'a pas vidé la corbeille (code 0x{code:X}).");
        }
        else if (c.Fichier is { } fichier)
        {
            var taille = File.Exists(fichier) ? new FileInfo(fichier).Length : 0;
            libere = FichiersProteges.Supprimer(fichier, Path.GetDirectoryName(fichier)!) ? taille : 0;
        }
        else libere = c.Dossiers.Sum(d => Vider(d, DateTime.Now - AgeMinimum));
        Journal.Ecrire($"[Nettoyage] {c.Nom} : {Taille(libere)} libérés");
        return libere;
    }

    internal static long Vider(string dossier, DateTime limite)
    {
        long libere = 0;
        foreach (var f in Anciens(dossier, limite).ToList())
        {
            var taille = f.Length;   // lue à l'énumération, encore connue après la suppression
            if (FichiersProteges.Supprimer(f.FullName, dossier)) libere += taille;
        }
        if (!EstVraiDossier(dossier)) return libere;
        // Puis les vieux dossiers devenus vides, du plus profond au moins profond. Windows refuse les autres.
        foreach (var d in new DirectoryInfo(dossier).EnumerateDirectories("*", OptionsLecture)
                     .Where(d => d.CreationTime < limite).OrderByDescending(d => d.FullName.Length).ToList())
            FichiersProteges.Supprimer(d.FullName, dossier);
        return libere;
    }

    public static string Taille(long octets) => octets >= 1e9 ? $"{octets / 1e9:0.0} Go" : $"{octets / 1e6:0} Mo";

    // ---------- Diagnostic ----------

    internal static ResultatDiagnostic Diagnostiquer() => Evaluer(Mesurer().Where(c => c.Selectionne).Sum(c => c.Octets));

    internal static ResultatDiagnostic Evaluer(long octets) => octets > 2e9
        ? new(Niveau.Attention, "Beaucoup de fichiers inutiles", $"{Taille(octets)} de fichiers temporaires et d'anciens rapports à supprimer sans risque.", "Nettoyer", "nettoyage")
        : new(Niveau.Ok, "Peu de fichiers inutiles", $"{Taille(octets)} de fichiers temporaires anciens. Aucune action nécessaire.", "Voir", "nettoyage");

    // ---------- Corbeille ----------

    private static long TailleCorbeille()
    {
        var info = new InfoCorbeille { Taille = Marshal.SizeOf<InfoCorbeille>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? info.Octets : 0;
    }

    /// <summary>Sans confirmation, sans fenêtre et sans son : l'appli a déjà posé la question.</summary>
    private const uint SansQuestion = 7;

    [StructLayout(LayoutKind.Sequential)]
    private struct InfoCorbeille { public int Taille; public long Octets; public long Elements; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
    private static extern int SHQueryRecycleBin(string? lecteur, ref InfoCorbeille info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")]
    private static extern int SHEmptyRecycleBin(IntPtr fenetre, string? lecteur, uint options);
}
