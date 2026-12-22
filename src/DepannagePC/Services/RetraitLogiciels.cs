using System.Text.RegularExpressions;

namespace DepannagePC.Services;

public sealed record LogicielNote(string Nom, string? Site);

/// <summary>
/// Garde la trace des logiciels retirés. L'appli ne désinstalle rien elle-même : elle compare la liste
/// des programmes avant et après, ce qui marche quel que soit l'outil utilisé, même après un redémarrage.
/// </summary>
public static class RetraitLogiciels
{
    /// <summary>Hors parcours, la référence ne vit que le temps de la session.</summary>
    private static List<LogicielNote>? _reference;

    /// <summary>
    /// Note dans l'historique les logiciels disparus depuis le dernier passage et renvoie leurs noms.
    /// Le premier appel ne fait que mémoriser la liste.
    /// </summary>
    public static List<string> Constater(IReadOnlyCollection<ProgrammeInstalle> actuels)
    {
        var parcours = Parcours.Courant;
        var reference = parcours is not null ? parcours.Logiciels : _reference;
        var disparus = reference is { Count: > 0 } ? Comparer(reference, actuels) : new();
        foreach (var l in disparus)
            Historique.Ajouter(new Changement
            {
                Module = "Logiciels",
                Description = "Logiciel retiré : " + l.Nom,
                Type = Historique.TypeLogicielRetire,
                Donnees = { ["site"] = l.Site },
            });

        _reference = actuels.Select(p => new LogicielNote(p.Nom, p.Site)).ToList();
        if (parcours is not null)
        {
            parcours.Logiciels = _reference;
            Parcours.Enregistrer();
        }
        return disparus.Select(l => l.Nom).ToList();
    }

    /// <summary>
    /// Une mise à jour change souvent le numéro dans le nom (« 7-Zip 24.09 » devient « 7-Zip 25.01 ») : ce
    /// n'est pas un retrait. On compte donc, sans les numéros, combien il reste de programmes du même nom.
    /// </summary>
    internal static List<LogicielNote> Comparer(IEnumerable<LogicielNote> avant, IEnumerable<ProgrammeInstalle> apres)
    {
        var restants = apres.GroupBy(p => SansVersion(p.Nom), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Nom).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        var disparus = new List<LogicielNote>();
        foreach (var groupe in avant.DistinctBy(l => l.Nom.ToLowerInvariant()).GroupBy(l => SansVersion(l.Nom), StringComparer.OrdinalIgnoreCase))
        {
            var encore = restants.GetValueOrDefault(groupe.Key) ?? new();
            var retires = groupe.Count() - encore.Count;
            if (retires > 0) disparus.AddRange(groupe.Where(l => !encore.Contains(l.Nom)).Take(retires));
        }
        return disparus;
    }

    /// <summary>Retire « 24.09 », « v2 » ou « (8.0.1) », mais garde « 7-Zip » ou « x64 ».</summary>
    private static string SansVersion(string nom) => string.Join(' ',
        nom.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => !Regex.IsMatch(m, @"^\(?v?\d[\d.\-_]*\)?$", RegexOptions.IgnoreCase)));
}
