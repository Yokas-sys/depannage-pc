using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DepannagePC.Services;

public sealed record PartProcesseur(string Nom, double Pourcent);

/// <summary>Mesure l'activité du processeur quand le PC ne devrait rien faire, sans compter DépannagePC.</summary>
public static class ActiviteRepos
{
    /// <summary>Au-delà, un programme travaille vraiment en arrière-plan.</summary>
    private const double Seuil = 15;

    /// <summary>Travail normal et passager de Windows : mises à jour, antivirus, indexation.</summary>
    private static readonly string[] Passagers =
        { "TiWorker", "TrustedInstaller", "MsMpEng", "SearchIndexer", "MoUsoCoreWorker", "CompatTelRunner", "WmiPrvSE", "ngen", "mscorsvw" };

    public static async Task<List<ResultatDiagnostic>> DiagnostiquerAsync()
    {
        var (total, programmes) = await MesurerAsync();
        return new() { Evaluer(total, programmes) };
    }

    /// <summary>Activité totale (en %) et part de chaque programme. Dure environ 6 secondes.</summary>
    public static async Task<(double Total, List<PartProcesseur> Programmes)> MesurerAsync()
    {
        // Laisse retomber l'activité causée par le reste du diagnostic.
        await Task.Delay(2000);
        var avant = Releve();
        var tempsAvant = TempsOccupe();
        var chrono = Stopwatch.StartNew();
        await Task.Delay(4000);
        var apres = Releve();
        var tempsApres = TempsOccupe();
        var capacite = chrono.Elapsed.TotalSeconds * Environment.ProcessorCount;

        var parts = apres.Where(p => avant.TryGetValue(p.Key, out var a) && a.nom == p.Value.nom)
            .Select(p => (p.Key, p.Value.nom, Pourcent: 100 * (p.Value.temps - avant[p.Key].temps).TotalSeconds / capacite)).ToList();
        var nous = parts.Where(p => p.Key == Environment.ProcessId).Sum(p => p.Pourcent);
        var total = Math.Clamp(100 * (tempsApres - tempsAvant).TotalSeconds / capacite - nous, 0, 100);
        var programmes = parts.Where(p => p.Key != Environment.ProcessId)
            .GroupBy(p => p.nom).Select(g => new PartProcesseur(g.Key, g.Sum(p => p.Pourcent))).ToList();
        return (total, programmes);
    }

    /// <summary>Programmes qui occupent le plus de mémoire, leurs processus additionnés (un navigateur en a des dizaines).</summary>
    public static string PlusGourmandsEnMemoire(int combien)
    {
        var parNom = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                if (p.Id is 0 or 4 || p.Id == Environment.ProcessId) continue;   // Windows lui-même et nous
                try { var nom = NomClair(p.ProcessName); parNom[nom] = parNom.GetValueOrDefault(nom) + p.PrivateMemorySize64; }
                catch { /* terminé entre-temps */ }
            }
        return string.Join(", ", parNom.OrderByDescending(p => p.Value).Take(combien).Select(p => $"{p.Key} ({p.Value / 1e6:0} Mo)"));
    }

    /// <summary>Les noms techniques qui reviennent partout, traduits ; les autres se reconnaissent d'eux-mêmes.</summary>
    internal static string NomClair(string processus) => processus.ToLowerInvariant() switch
    {
        "svchost" => "services de Windows",
        "msmpeng" => "antivirus de Windows",
        "explorer" => "bureau et Explorateur",
        "dwm" => "affichage de Windows",
        "searchhost" or "searchindexer" => "recherche de Windows",
        "msedge" or "msedgewebview2" => "Edge",
        _ => processus,
    };

    private static Dictionary<int, (string nom, TimeSpan temps)> Releve()
    {
        var releve = new Dictionary<int, (string, TimeSpan)>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                if (p.Id == 0) continue;   // processus inactif
                try { releve[p.Id] = (p.ProcessName, p.TotalProcessorTime); }
                catch { /* processus protégé ou terminé entre-temps */ }
            }
        return releve;
    }

    private static TimeSpan TempsOccupe()
    {
        if (!GetSystemTimes(out var inactif, out var noyau, out var utilisateur))
            throw new InvalidOperationException("Mesure du processeur impossible.");
        return TimeSpan.FromTicks(noyau + utilisateur - inactif);   // le temps noyau inclut le temps inactif
    }

    internal static ResultatDiagnostic Evaluer(double total, IEnumerable<PartProcesseur> programmes)
    {
        if (total <= Seuil)
            return new(Niveau.Ok, "Activité du processeur normale au repos", $"{total:0} % d'activité lorsque le PC est au repos.");
        var gourmands = programmes.Where(p => p.Pourcent >= 2).OrderByDescending(p => p.Pourcent).Take(3).ToList();
        var detail = $"{total:0} % d'activité alors que le PC devrait être au repos.";
        if (gourmands.Count > 0)
            detail += " Principaux programmes concernés : " + string.Join(", ", gourmands.Select(p => $"{NomClair(p.Nom)} ({p.Pourcent:0} %)")) + ".";
        detail += gourmands.Count > 0 && Passagers.Contains(gourmands[0].Nom, StringComparer.OrdinalIgnoreCase)
            ? " C'est un travail normal de Windows (mise à jour, antivirus…) : relancez le diagnostic dans une demi-heure."
            : " Si des programmes sont ouverts ou si le PC vient d'être allumé, fermez-les, patientez quelques minutes et relancez le diagnostic. Si un nom inconnu reste en tête, lancez une analyse antivirus.";
        return new(Niveau.Attention, "Activité élevée du processeur au repos", detail);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long inactif, out long noyau, out long utilisateur);
}
