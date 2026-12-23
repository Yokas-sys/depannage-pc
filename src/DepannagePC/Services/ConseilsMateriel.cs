using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DepannagePC.Services;

/// <summary>Barrette de mémoire. Vitesses en MT/s, comme sur l'emballage ; 0 si la carte mère ne les donne pas.</summary>
public sealed record Barrette(int Actuelle, int Annoncee, string Reference);

public sealed record Ecran(string Nom, int Largeur, int Hauteur, int Actuelle, int Maximale);

/// <summary>
/// Matériel qui fonctionne sous ses capacités à cause d'un réglage. Conseils seulement : la mémoire se règle dans le
/// BIOS, hors de portée de l'application, et l'écran dans une page de Windows qui revient seule en arrière en cas d'écran noir.
/// </summary>
public static class ConseilsMateriel
{
    public static List<ResultatDiagnostic> Diagnostiquer() =>
        new[] { EvaluerMemoire(LireBarrettes(), SanteMateriel.BatteriePresente()) }.Concat(LireEcrans().Select(EvaluerEcran)).OfType<ResultatDiagnostic>().ToList();

    // ---------- Mémoire ----------

    private static List<Barrette> LireBarrettes()
    {
        using var recherche = new ManagementObjectSearcher("SELECT Speed, ConfiguredClockSpeed, PartNumber FROM Win32_PhysicalMemory");
        using var trouvees = recherche.Get();
        var barrettes = new List<Barrette>();
        foreach (var b in trouvees.Cast<ManagementObject>())
            using (b)
                barrettes.Add(new(Convert.ToInt32(b["ConfiguredClockSpeed"] ?? 0), Convert.ToInt32(b["Speed"] ?? 0), b["PartNumber"]?.ToString() ?? ""));
        return barrettes;
    }

    /// <summary>Vitesse écrite dans la référence du fabricant, suivie de la latence : « F4-3200C16 », « CMK32GX4M2D3600C18 ».</summary>
    internal static int VitesseDeReference(string reference) =>
        Regex.Match(reference, @"(?<!\d)([2-9]\d00|2133|2666|2933|3333|3466|3733|3866|4133|4266)C\d\d", RegexOptions.IgnoreCase) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    /// <summary>Un ordinateur portable n'offre pas ce réglage : rien n'est conseillé.</summary>
    internal static ResultatDiagnostic? EvaluerMemoire(IReadOnlyCollection<Barrette> barrettes, bool portable)
    {
        if (portable || barrettes.Count == 0 || barrettes.Any(b => b.Actuelle <= 0)) return null;
        var actuelle = barrettes.Min(b => b.Actuelle);
        // Toutes les barrettes vont à la vitesse de la plus lente.
        var possible = barrettes.Min(b => Math.Max(b.Annoncee, VitesseDeReference(b.Reference)));
        // Au-delà du double, la carte mère indique la fréquence (MHz) au lieu du débit (MT/s) : rien n'est bridé.
        if (possible < actuelle * 1.1 || possible > actuelle * 1.9) return null;
        return new(Niveau.Conseil, "Mémoire vive sous sa vitesse prévue",
            $"Elle fonctionne à {actuelle} MT/s alors qu'elle est prévue pour {possible}. Le profil XMP ou EXPO s'active dans le BIOS. Gain possible dans les jeux et les logiciels exigeants. " +
            "Si le PC devient instable ensuite, désactivez ce profil.");
    }

    // ---------- Écrans ----------

    internal static ResultatDiagnostic? EvaluerEcran(Ecran e) => e.Actuelle < 24 || e.Maximale - e.Actuelle < 10 ? null
        : new(Niveau.Conseil, "Écran sous sa fluidité maximale",
            $"{e.Nom} affiche {e.Actuelle} images par seconde et peut en afficher {e.Maximale} en {e.Largeur} × {e.Hauteur}. Dans la page de Windows, choisissez la fréquence la plus élevée. " +
            "Sur un ordinateur portable, une fréquence élevée réduit l'autonomie.", "Régler") { Lien = "ms-settings:display-advanced" };

    private static List<Ecran> LireEcrans()
    {
        var ecrans = new List<Ecran>();
        if (GetSystemMetrics(SessionDistante) != 0) return ecrans;   // l'écran est celui d'un autre PC
        var taillePeripherique = Marshal.SizeOf<Peripherique>();
        var peripherique = new Peripherique { Taille = taillePeripherique };
        for (uint i = 0; EnumDisplayDevices(null, i, ref peripherique, 0); i++, peripherique = new() { Taille = taillePeripherique })
        {
            if ((peripherique.Etat & AfficheLeBureau) == 0 || LireMode(peripherique.Nom, ModeActuel) is not { } actuel) continue;
            var maximale = actuel.Frequence;
            // Windows ne liste ici que les modes acceptés par l'écran.
            for (var m = 0; LireMode(peripherique.Nom, m) is { } mode; m++)
                if ((mode.Largeur, mode.Hauteur) == (actuel.Largeur, actuel.Hauteur) && (mode.Options & Entrelace) == 0) maximale = Math.Max(maximale, mode.Frequence);
            var ecran = new Peripherique { Taille = taillePeripherique };
            var nom = EnumDisplayDevices(peripherique.Nom, 0, ref ecran, 0) && ecran.Description.Length > 0 ? ecran.Description : "L'écran";
            ecrans.Add(new(nom, actuel.Largeur, actuel.Hauteur, actuel.Frequence, maximale));
        }
        return ecrans;
    }

    private static Mode? LireMode(string peripherique, int numero)
    {
        var mode = new Mode { Taille = (short)Marshal.SizeOf<Mode>() };
        return EnumDisplaySettings(peripherique, numero, ref mode) ? mode : null;
    }

    private const int AfficheLeBureau = 1, ModeActuel = -1, Entrelace = 2, SessionDistante = 0x1000;

    /// <summary>DISPLAY_DEVICE.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Peripherique
    {
        public int Taille;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nom;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public int Etat;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Identifiant;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Cle;
    }

    /// <summary>DEVMODE, dans sa version pour les écrans.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Mode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nom;
        public short Version, VersionPilote, Taille, TailleExtra;
        public int Champs, PositionX, PositionY, Orientation, Adaptation;
        public short Couleur, Duplex, ResolutionY, OptionTT, Assemblage;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Formulaire;
        public short PixelsParPouce;
        public int BitsParPixel, Largeur, Hauteur, Options, Frequence;
        public int MethodeIcm, IntentionIcm, Support, Trame, Reserve1, Reserve2, DecalageX, DecalageY;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")]
    private static extern bool EnumDisplayDevices(string? peripherique, uint numero, ref Peripherique resultat, uint options);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
    private static extern bool EnumDisplaySettings(string peripherique, int numero, ref Mode mode);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int numero);
}
