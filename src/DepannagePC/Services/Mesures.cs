using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace DepannagePC.Services;

/// <summary>Photo du PC au repos, prise au début du parcours puis après le redémarrage.</summary>
public sealed class Mesure
{
    public DateTime Date { get; set; }
    public double MemoireUtiliseeGo { get; set; }
    public double MemoireTotaleGo { get; set; }
    public int Processus { get; set; }
    public double Processeur { get; set; }
    public int ProgrammesDemarrage { get; set; }
    public double EspaceLibreGo { get; set; }
    /// <summary>Durée du dernier allumage selon Windows ; null s'il ne l'a pas (encore) notée.</summary>
    public double? DemarrageSecondes { get; set; }
    public double AllumeDepuisHeures { get; set; }
}

public enum Evolution { Mieux, Pareil, MoinsBien }

public sealed record LigneComparaison(string Nom, string Avant, string Apres, Evolution Evolution)
{
    public string Texte => Evolution switch { Evolution.Mieux => "Amélioré", Evolution.Pareil => "Stable", _ => "Dégradé" };
    /// <summary>Couleur du verdict (lisible sur fond sombre, voir ContrasteTests).</summary>
    public string Couleur => Evolution switch { Evolution.Mieux => "#4ADE80", Evolution.Pareil => "#C3C9D4", _ => "#FBBF24" };
}

public static class Mesures
{
    /// <summary>Juste après l'allumage, Windows travaille encore : mesurer trop tôt fausserait la comparaison.</summary>
    private static readonly TimeSpan Stabilisation = TimeSpan.FromMinutes(3);

    public static async Task<Mesure> ReleverAsync(IProgress<string>? progression = null, CancellationToken annulation = default)
    {
        while (Stabilisation - TimeSpan.FromMilliseconds(Environment.TickCount64) is { Ticks: > 0 } reste)
        {
            progression?.Report($"Windows termine son démarrage. Mesure dans {Math.Ceiling(reste.TotalSeconds):0} secondes : n'utilisez pas le PC.");
            await Task.Delay(1000, annulation);
        }
        progression?.Report("Mesure du PC au repos pendant quelques secondes. N'utilisez pas le PC.");
        return await Task.Run(async () =>
        {
            var (processeur, _) = await ActiviteRepos.MesurerAsync();
            var memoire = new EtatMemoire { Taille = Marshal.SizeOf<EtatMemoire>() };
            if (!GlobalMemoryStatusEx(ref memoire)) throw new InvalidOperationException("Windows n'a pas fourni l'état de la mémoire.");
            var processus = System.Diagnostics.Process.GetProcesses();
            foreach (var p in processus) p.Dispose();
            return new Mesure
            {
                Date = DateTime.Now,
                MemoireTotaleGo = memoire.Totale / 1073741824.0,
                MemoireUtiliseeGo = (memoire.Totale - memoire.Libre) / 1073741824.0,
                Processus = processus.Length,
                Processeur = processeur,
                ProgrammesDemarrage = Demarrage.Lister().Count(e => e.Active),
                EspaceLibreGo = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace / 1e9,
                DemarrageSecondes = DureeDemarrage(),
                AllumeDepuisHeures = Environment.TickCount64 / 3_600_000.0,
            };
        }, annulation);
    }

    /// <summary>
    /// Durée du dernier démarrage, notée par Windows (événement 100 de Diagnostics-Performance).
    /// Null si elle concerne un allumage précédent : Windows l'écrit parfois avec retard, ou jamais.
    /// </summary>
    private static double? DureeDemarrage()
    {
        try
        {
            using var lecteur = new EventLogReader(new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational",
                PathType.LogName, "*[System[EventID=100]]") { ReverseDirection = true });
            using var e = lecteur.ReadEvent();
            if (e?.TimeCreated is not { } date || date < DateTime.Now.AddMilliseconds(-Environment.TickCount64)) return null;
            return LireDuree(e.ToXml());
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            Journal.Ecrire("Durée du démarrage : " + ex.Message);
            return null;
        }
    }

    internal static double? LireDuree(string xml) =>
        double.TryParse(XDocument.Parse(xml).Descendants().FirstOrDefault(d => d.Name.LocalName == "Data" && (string?)d.Attribute("Name") == "BootTime")?.Value,
            System.Globalization.CultureInfo.InvariantCulture, out var ms) ? ms / 1000 : null;

    /// <summary>Les petites variations normales comptent comme « Pareil » : pas de fausse victoire.</summary>
    internal static List<LigneComparaison> Comparer(Mesure a, Mesure b)
    {
        static Evolution Juger(double avant, double apres, double marge, bool baisseVoulue = true)
        {
            var gain = baisseVoulue ? avant - apres : apres - avant;
            return gain > marge ? Evolution.Mieux : gain < -marge ? Evolution.MoinsBien : Evolution.Pareil;
        }
        var lignes = new List<LigneComparaison>
        {
            new("Mémoire utilisée au repos", $"{a.MemoireUtiliseeGo:0.0} Go", $"{b.MemoireUtiliseeGo:0.0} Go", Juger(a.MemoireUtiliseeGo, b.MemoireUtiliseeGo, 0.2)),
            new("Processus en arrière-plan", $"{a.Processus}", $"{b.Processus}", Juger(a.Processus, b.Processus, 5)),
            new("Processeur au repos", $"{a.Processeur:0} %", $"{b.Processeur:0} %", Juger(a.Processeur, b.Processeur, 3)),
            new("Programmes au démarrage", $"{a.ProgrammesDemarrage}", $"{b.ProgrammesDemarrage}", Juger(a.ProgrammesDemarrage, b.ProgrammesDemarrage, 0)),
            new("Espace libre sur le disque", $"{a.EspaceLibreGo:0.0} Go", $"{b.EspaceLibreGo:0.0} Go", Juger(a.EspaceLibreGo, b.EspaceLibreGo, 0.5, baisseVoulue: false)),
        };
        if (a.DemarrageSecondes is { } da && b.DemarrageSecondes is { } db)
            lignes.Add(new("Durée du démarrage", $"{da:0} s", $"{db:0} s", Juger(da, db, 3)));
        return lignes;
    }

    /// <summary>Honnêteté : après des jours d'allumage, redémarrer suffit déjà à libérer de la mémoire.</summary>
    internal static string? Reserve(Mesure avant) => avant.AllumeDepuisHeures < 24 ? null
        : $"Le PC était allumé depuis {avant.AllumeDepuisHeures / 24:0} jour(s) à la première mesure : une partie du gain en mémoire vient du redémarrage lui-même.";

    [StructLayout(LayoutKind.Sequential)]
    private struct EtatMemoire
    {
        public int Taille, Charge;
        public ulong Totale, Libre, TotalePage, LibrePage, TotaleVirtuelle, LibreVirtuelle, LibreEtendue;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref EtatMemoire etat);
}
