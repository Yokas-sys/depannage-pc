namespace DepannagePC.Services;

/// <summary>
/// Signes relevés par le diagnostic qui dépassent ce qu'un logiciel peut réparer. Simple information : rien n'est
/// bloqué ni modifié. Chaque vérification décide elle-même si elle en est un (<see cref="ResultatDiagnostic.Technicien"/>).
/// </summary>
public static class AvisTechnicien
{
    public const string Titre = "L'avis d'un technicien est conseillé";

    public const string Conseil = "Sauvegardez d'abord les documents importants. La cause est peut-être matérielle, et ce logiciel ne peut pas la réparer : " +
        "un informaticien de proximité pourra la confirmer. Il s'agit d'une estimation, pas d'une certitude.";

    public static List<string> Raisons(IEnumerable<ResultatDiagnostic> resultats) =>
        resultats.Select(r => r.Technicien).OfType<string>().Distinct().ToList();

    /// <summary>Texte complet de l'avertissement, ou null si aucun signe n'a été relevé.</summary>
    public static string? Rediger(IReadOnlyCollection<string> raisons) =>
        raisons.Count == 0 ? null : string.Join("\n", raisons.Select(r => "•  " + r)) + "\n" + Conseil;
}
