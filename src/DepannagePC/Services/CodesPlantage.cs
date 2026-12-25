namespace DepannagePC.Services;

/// <summary>Partie du PC vers laquelle un code oriente. Aucune : le code seul ne permet pas de le dire.</summary>
public enum Origine { Aucune, Graphique, Memoire, Disque, Processeur, Veille }

public sealed record CodePlantage(string Nom, string Sens, Origine Origine = Origine.Aucune);

/// <summary>
/// Codes d'arrêt de Windows les plus fréquents, avec leur nom officiel (référence de Microsoft) et leur sens courant.
/// Les codes d'affichage sans arrêt (« live dump ») viennent de la même référence.
/// </summary>
public static class CodesPlantage
{
    private static readonly Dictionary<uint, CodePlantage> Connus = new()
    {
        [0x0A] = new("IRQL_NOT_LESS_OR_EQUAL", "souvent un pilote"),
        [0x19] = new("BAD_POOL_HEADER", "souvent un pilote ou la mémoire vive"),
        [0x1A] = new("MEMORY_MANAGEMENT", "souvent la mémoire vive", Origine.Memoire),
        [0x1E] = new("KMODE_EXCEPTION_NOT_HANDLED", "souvent un pilote"),
        [0x3B] = new("SYSTEM_SERVICE_EXCEPTION", "souvent un pilote ou un fichier Windows endommagé"),
        [0x50] = new("PAGE_FAULT_IN_NONPAGED_AREA", "souvent la mémoire vive ou un pilote", Origine.Memoire),
        [0x7A] = new("KERNEL_DATA_INPAGE_ERROR", "souvent le disque", Origine.Disque),
        [0x7B] = new("INACCESSIBLE_BOOT_DEVICE", "Windows n'a pas pu accéder au disque de démarrage", Origine.Disque),
        [0x7E] = new("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "souvent un pilote"),
        [0x9F] = new("DRIVER_POWER_STATE_FAILURE", "souvent un pilote qui gère mal la mise en veille", Origine.Veille),
        [0xC2] = new("BAD_POOL_CALLER", "souvent un pilote"),
        [0xD1] = new("DRIVER_IRQL_NOT_LESS_OR_EQUAL", "souvent un pilote, réseau par exemple"),
        [0xEF] = new("CRITICAL_PROCESS_DIED", "un composant vital de Windows s'est arrêté"),
        [0xF4] = new("CRITICAL_OBJECT_TERMINATION", "souvent le disque ou un fichier Windows endommagé", Origine.Disque),
        [0x101] = new("CLOCK_WATCHDOG_TIMEOUT", "souvent le processeur, une surchauffe ou un overclocking", Origine.Processeur),
        [0x113] = new("VIDEO_DXGKRNL_FATAL_ERROR", "souvent la carte graphique ou son pilote", Origine.Graphique),
        [0x116] = new("VIDEO_TDR_FAILURE", "souvent la carte graphique ou son pilote", Origine.Graphique),
        [0x119] = new("VIDEO_SCHEDULER_INTERNAL_ERROR", "souvent la carte graphique ou son pilote", Origine.Graphique),
        [0x124] = new("WHEA_UNCORRECTABLE_ERROR", "erreur matérielle : processeur, mémoire, alimentation ou overclocking", Origine.Processeur),
        [0x133] = new("DPC_WATCHDOG_VIOLATION", "souvent un pilote ou le disque"),
        [0x139] = new("KERNEL_SECURITY_CHECK_FAILURE", "souvent un pilote ou la mémoire vive"),
        [0x154] = new("UNEXPECTED_STORE_EXCEPTION", "souvent le disque ou la mémoire vive", Origine.Disque),

        // Enregistrés sans arrêt de Windows : l'écran devient noir ou se fige, puis revient, ou pas.
        [0x117] = new("VIDEO_TDR_TIMEOUT_DETECTED", "le pilote d'affichage a cessé de répondre, puis a été relancé", Origine.Graphique),
        [0x141] = new("VIDEO_ENGINE_TIMEOUT_DETECTED", "la carte graphique a cessé de répondre", Origine.Graphique),
        [0x142] = new("VIDEO_TDR_APPLICATION_BLOCKED", "un programme a bloqué la carte graphique plusieurs fois", Origine.Graphique),
        [0x187] = new("VIDEO_DWMINIT_TIMEOUT_FALLBACK_BDD", "l'affichage n'a pas pu démarrer normalement", Origine.Graphique),
        [0x193] = new("VIDEO_DXGKRNL_LIVEDUMP", "erreur du système d'affichage", Origine.Graphique),
        [0x1A8] = new("VIDEO_DXGKRNL_BLACK_SCREEN_LIVEDUMP", "Windows a détecté un écran noir", Origine.Graphique),
        [0x1B0] = new("VIDEO_MINIPORT_FAILED_LIVEDUMP", "le pilote d'affichage a échoué", Origine.Graphique),
        [0x1B8] = new("VIDEO_MINIPORT_BLACK_SCREEN_LIVEDUMP", "le pilote d'affichage a signalé un écran noir", Origine.Graphique),
    };

    /// <summary>Les fichiers de plantage notent certains codes avec un 1 devant (0x1000007E pour 0x7E).</summary>
    internal static uint Normaliser(uint code) => code & 0xEFFFFFFF;

    public static CodePlantage? Chercher(uint code) => Connus.GetValueOrDefault(Normaliser(code));

    public static string Afficher(uint code) => $"0x{Normaliser(code):X}";

    /// <summary>Rang du paramètre qui contient l'adresse fautive, d'après la référence de Microsoft ; null si le code n'en donne pas.</summary>
    internal static int? ParametreAdresse(uint code) => Normaliser(code) switch
    {
        0x0A or 0xD1 or 0xC5 => 3,
        0x50 => 2,
        0x1E or 0x3B or 0x7E or 0x8E or 0x116 or 0x117 or 0x141 => 1,
        _ => null,
    };
}
