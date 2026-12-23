using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Xml.Linq;

namespace DepannagePC.Services;

/// <summary>Élément signalé par Windows comme ayant ralenti le démarrage.</summary>
public sealed record Ralentisseur(string Nom, double Secondes);

/// <summary>Durée du démarrage, mesurée par Windows (journal Diagnostics-Performance), et ce qui le ralentit. Lecture seule.</summary>
public static class DureeDemarrage
{
    private const string NomJournal = "Microsoft-Windows-Diagnostics-Performance/Operational";
    // 100 : durée totale. 101, 102, 103 et 109 : programme, pilote, service ou périphérique plus lent que d'habitude.
    private const int Demarrage = 100;
    private static readonly int[] Lenteurs = { 101, 102, 103, 109 };
    /// <summary>Windows compte jusqu'au retour au calme du PC, bien après l'affichage du bureau.</summary>
    private const double Long = 120;

    /// <summary>
    /// Durée du dernier démarrage. Null si elle concerne un allumage précédent : Windows l'écrit parfois avec retard, ou jamais.
    /// </summary>
    public static double? Lire()
    {
        try { return LireAllumage().Duree; }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            Journal.Ecrire("Durée du démarrage : " + ex.Message);
            return null;
        }
    }

    public static ResultatDiagnostic? Diagnostiquer()
    {
        var (duree, lents) = LireAllumage();
        return duree is { } d ? Evaluer(d, lents) : null;
    }

    private static (double? Duree, List<Ralentisseur> Lents) LireAllumage()
    {
        // Certaines éditions de Windows n'ont pas ce journal : la durée est inconnue, ce n'est pas une erreur.
        if (!EventLogSession.GlobalSession.GetLogNames().Contains(NomJournal)) return (null, new());
        double? duree = null;
        var lents = new List<Ralentisseur>();
        var allumage = DateTime.Now.AddMilliseconds(-Environment.TickCount64);
        using var lecteur = new EventLogReader(new EventLogQuery(NomJournal, PathType.LogName,
            $"*[System[({string.Join(" or ", Lenteurs.Append(Demarrage).Select(i => "EventID=" + i))})]]") { ReverseDirection = true });
        while (true)
        {
            using var e = lecteur.ReadEvent();
            if (e?.TimeCreated is not { } date || date < allumage) return (duree, lents);
            var xml = e.ToXml();
            if (e.Id == Demarrage) duree ??= LireDuree(xml);
            else if (LireRalentisseur(xml) is { } lent) lents.Add(lent);
        }
    }

    private static string? Donnee(XDocument xml, string nom) =>
        xml.Descendants().FirstOrDefault(d => d.Name.LocalName == "Data" && (string?)d.Attribute("Name") == nom)?.Value.Trim();

    private static double? Secondes(string? ms) => double.TryParse(ms, CultureInfo.InvariantCulture, out var v) ? v / 1000 : null;

    internal static double? LireDuree(string xml) => Secondes(Donnee(XDocument.Parse(xml), "BootTime"));

    internal static Ralentisseur? LireRalentisseur(string xml)
    {
        var x = XDocument.Parse(xml);
        var nom = Donnee(x, "FriendlyName") is { Length: > 0 } clair ? clair : Donnee(x, "Name");
        return !string.IsNullOrEmpty(nom) && Secondes(Donnee(x, "TotalTime")) is { } s and >= 1 ? new(nom, s) : null;
    }

    internal static ResultatDiagnostic Evaluer(double duree, IEnumerable<Ralentisseur> lents)
    {
        var pires = lents.GroupBy(l => l.Nom, StringComparer.OrdinalIgnoreCase).Select(g => new Ralentisseur(g.Key, g.Max(l => l.Secondes)))
            .OrderByDescending(l => l.Secondes).Take(3).Select(l => $"{l.Nom} ({l.Secondes:0} s)").ToList();
        var detail = $"{duree:0} secondes entre l'allumage et le retour au calme du PC, bureau et programmes compris." +
                     (pires.Count > 0 ? $" Plus lents que d'habitude selon Windows : {string.Join(", ", pires)}." : "");
        return duree >= Long
            ? new(Niveau.Attention, "Démarrage long", detail + " Désactivez les programmes inutiles au démarrage. Si Windows est installé sur un disque dur classique, un SSD est le meilleur remède.", "Voir", "startup")
            : new(Niveau.Ok, "Durée de démarrage normale", detail);
    }
}
