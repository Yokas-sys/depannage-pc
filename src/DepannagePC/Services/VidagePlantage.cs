using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace DepannagePC.Services;

/// <summary>Un pilote chargé au moment du plantage, avec sa place en mémoire.</summary>
public sealed record PiloteCharge(string Chemin, ulong Debut, uint Taille)
{
    public string Nom => Chemin[(Chemin.LastIndexOf('\\') + 1)..];
    internal bool Contient(ulong adresse) => adresse >= Debut && adresse - Debut < Taille;
}

/// <summary>
/// Lecture d'un fichier de plantage de Windows 64 bits (C:\Windows\Minidump, MEMORY.DMP), sans outil de Microsoft.
/// Le format n'est pas documenté officiellement : les positions viennent du projet libre Rizin
/// (librz/bin/format/dmp/dmp_specs.h) et ont été vérifiées sur un vrai fichier.
/// Chaque position lue dans le fichier est contrôlée : un fichier incomplet donne moins d'informations, jamais une erreur.
/// </summary>
public sealed record VidagePlantage
{
    public required string Fichier { get; init; }
    /// <summary>Moment du plantage, à l'heure du PC.</summary>
    public DateTime Date { get; init; }
    public uint Code { get; init; }
    public ulong[] Parametres { get; init; } = [];
    public TimeSpan Allume { get; init; }
    /// <summary>Pilote auquel appartient l'adresse fautive donnée par Windows, s'il y en a une.</summary>
    public PiloteCharge? Designe { get; init; }
    /// <summary>Pilotes en cours d'exécution lors du plantage, du plus récent au plus ancien.</summary>
    public IReadOnlyList<PiloteCharge> EnCours { get; init; } = [];

    private const int TailleEntete = 0x2000, TailleEntreePilote = 0x90, VidageReduit = 4;
    private const long TailleMaximale = 32 << 20;

    /// <summary>Contenu du fichier, ou null si ce n'est pas un fichier de plantage lisible.</summary>
    public static VidagePlantage? Lire(string fichier)
    {
        using var flux = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var entete = new byte[TailleEntete];
        if (flux.ReadAtLeast(entete, TailleEntete, throwOnEndOfStream: false) < TailleEntete) return null;
        // MEMORY.DMP peut peser plusieurs Go : seul un vidage réduit est lu en entier.
        if (Entier(entete, 0xF98) != VidageReduit || flux.Length > TailleMaximale) return Interpreter(fichier, entete);
        var tout = new byte[flux.Length];
        flux.Position = 0;
        var lus = flux.ReadAtLeast(tout, tout.Length, throwOnEndOfStream: false);
        return Interpreter(fichier, tout.AsSpan(0, lus));
    }

    internal static VidagePlantage? Interpreter(string fichier, ReadOnlySpan<byte> d)
    {
        if (d.Length < TailleEntete || !d[..8].SequenceEqual("PAGEDU64"u8)) return null;
        var parametres = new ulong[4];
        for (var i = 0; i < 4; i++) parametres[i] = Long(d, 0x40 + 8 * i);
        var date = Long(d, 0xFA8);
        // Au-delà, DateTime refuserait la valeur ; un fichier endommagé peut contenir n'importe quoi.
        if (date is 0 or > 2_650_467_743_999_999_999) return null;
        var vidage = new VidagePlantage
        {
            Fichier = fichier, Code = Entier(d, 0x38), Parametres = parametres,
            Date = DateTime.FromFileTimeUtc((long)date).ToLocalTime(),
            Allume = TimeSpan.FromTicks((long)Math.Min(Long(d, 0x1030), (ulong)TimeSpan.FromDays(3650).Ticks)),
        };
        if (Entier(d, 0xF98) != VidageReduit) return vidage;

        var pilotes = LirePilotes(d);
        var adresse = CodesPlantage.ParametreAdresse(vidage.Code) is { } rang ? parametres[rang] : 0;
        return vidage with { Designe = pilotes.Find(p => p.Contient(adresse)), EnCours = LirePile(d, pilotes) };
    }

    private static List<PiloteCharge> LirePilotes(ReadOnlySpan<byte> d)
    {
        var liste = new List<PiloteCharge>();
        var debut = Entier(d, 0x2030);
        var nombre = Math.Min(Entier(d, 0x2034), 2000);
        for (var i = 0; i < nombre; i++)
        {
            var entree = debut + (long)i * TailleEntreePilote;
            // L'entrée commence par la position du nom ; la fiche du pilote suit, 8 octets plus loin.
            if (Texte(d, Entier(d, entree)) is { Length: > 0 } chemin && Entier(d, entree + 0x48) is > 0 and var taille)
                liste.Add(new(chemin, Long(d, entree + 0x38), taille));
        }
        return liste;
    }

    /// <summary>
    /// Toute valeur de la pile qui tombe dans un pilote le désigne. C'est moins précis que WinDbg : une ancienne adresse
    /// peut subsister dans la pile. Le résultat est donc un indice, présenté comme tel.
    /// </summary>
    private static List<PiloteCharge> LirePile(ReadOnlySpan<byte> d, List<PiloteCharge> pilotes)
    {
        var vus = new List<PiloteCharge>();
        long debut = Entier(d, 0x2028), taille = Math.Min(Entier(d, 0x202C), 1 << 20);
        for (var p = debut; p + 8 <= debut + taille && p + 8 <= d.Length; p += 8)
        {
            var valeur = Long(d, p);
            if (valeur >> 47 == 0) continue;   // les pilotes sont tous dans la moitié haute de la mémoire
            if (pilotes.Find(x => x.Contient(valeur)) is { } pilote && !vus.Contains(pilote)) vus.Add(pilote);
        }
        return vus;
    }

    private static uint Entier(ReadOnlySpan<byte> d, long position) =>
        position >= 0 && position + 4 <= d.Length ? BinaryPrimitives.ReadUInt32LittleEndian(d[(int)position..]) : 0;

    private static ulong Long(ReadOnlySpan<byte> d, long position) =>
        position >= 0 && position + 8 <= d.Length ? BinaryPrimitives.ReadUInt64LittleEndian(d[(int)position..]) : 0;

    /// <summary>Nombre de caractères sur 4 octets, puis le texte en UTF-16.</summary>
    private static string? Texte(ReadOnlySpan<byte> d, uint position)
    {
        var longueur = Entier(d, position);
        if (position == 0 || longueur is 0 or > 1024 || position + 4L + longueur * 2 > d.Length) return null;
        return Encoding.Unicode.GetString(d.Slice((int)position + 4, (int)longueur * 2)).TrimEnd('\0');
    }
}
