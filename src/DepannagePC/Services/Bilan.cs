using System.Net;
using System.Text;

namespace DepannagePC.Services;

public enum Resultat { NonVerifie, Resolu, Partiel, Persiste }

/// <summary>Tout ce que montre le bilan. Séparé de la mise en page pour être vérifié sans Windows.</summary>
public sealed record ContenuBilan
{
    public required string Pc { get; init; }
    public required string Windows { get; init; }
    public required DateTime Debut { get; init; }
    public required DateTime Fin { get; init; }
    public string Intervenant { get; init; } = "";
    public string Probleme { get; init; } = "";
    public Resultat Resultat { get; init; }
    public string Remarques { get; init; } = "";
    public IReadOnlyList<LigneComparaison> Comparaison { get; init; } = [];
    public IReadOnlyList<string> Actions { get; init; } = [];
    public IReadOnlyList<string> Retires { get; init; } = [];
    public IReadOnlyList<string> Reglages { get; init; } = [];
    /// <summary>Null si la vérification finale n'a pas pu se faire : ne pas laisser croire que tout va bien.</summary>
    public IReadOnlyList<string>? ASurveiller { get; init; }
}

/// <summary>
/// Bilan remis au propriétaire du PC : une page web autonome, imprimable, qui ne dépend d'aucun site.
/// Rien n'est envoyé en ligne.
/// </summary>
public static class Bilan
{
    /// <summary>Réunit le parcours, les changements encore en place dans l'Historique et la vérification finale.</summary>
    public static ContenuBilan Rassembler(SuiviParcours suivi, IEnumerable<Changement> historique, IEnumerable<ResultatDiagnostic>? diagnostic)
    {
        var changements = historique.Where(c => c.Date >= suivi.Debut && !c.Annule).ToList();
        var retires = changements.Where(c => c.Type == Historique.TypeLogicielRetire).Select(c => c.Description[(c.Description.IndexOf(':') + 1)..].Trim())
            .Where(nom => !suivi.Actions.Contains(Reinstallation.Note(nom)));
        return new()
        {
            Pc = Environment.MachineName,
            Windows = WindowsAJour.NomComplet(),
            Debut = suivi.Debut,
            Fin = DateTime.Now,
            Intervenant = suivi.Intervenant,
            Probleme = suivi.Probleme,
            Resultat = suivi.Resultat,
            Remarques = suivi.Remarques,
            Comparaison = suivi is { Avant: { } avant, Apres: { } apres } ? Mesures.Comparer(avant, apres) : [],
            Actions = suivi.Actions,
            Retires = retires.Distinct().ToList(),
            Reglages = changements.Where(c => c.Type != Historique.TypeLogicielRetire).Select(c => c.Description).Distinct().ToList(),
            ASurveiller = diagnostic?.Where(r => r.Niveau is Niveau.Probleme or Niveau.Attention).OrderByDescending(r => r.Niveau == Niveau.Probleme).Select(r => r.Titre)
                .Concat(suivi.AReinstaller.Select(l => "Logiciel à réinstaller : " + l.Nom)).ToList(),
        };
    }

    public static string Texte(Resultat r) => r switch
    {
        Resultat.Resolu => "Problème résolu",
        Resultat.Partiel => "Problème partiellement résolu",
        Resultat.Persiste => "Problème toujours présent",
        _ => "Résultat non vérifié",
    };

    // ---------- Mise en page ----------

    // Fond clair et couleurs lisibles une fois imprimées en noir et blanc : le texte dit toujours la même chose que la couleur.
    private const string Style =
        "body{font:15px/1.5 'Segoe UI',Arial,sans-serif;color:#1f2937;max-width:800px;margin:32px auto;padding:0 24px}" +
        "h1{font-size:26px;margin:0 0 4px}h2{font-size:18px;margin:28px 0 8px;border-bottom:2px solid #2563eb;padding-bottom:4px}" +
        ".discret{color:#4b5563}.resultat{display:inline-block;padding:6px 14px;border:2px solid;border-radius:4px;font-weight:600}" +
        ".Resolu{color:#166534}.Partiel,.NonVerifie{color:#92400e}.Persiste{color:#b91c1c}" +
        "table{border-collapse:collapse;width:100%}th,td{text-align:left;padding:6px 10px;border-bottom:1px solid #d1d5db}" +
        "ul{margin:0;padding-left:22px}li{margin:3px 0;break-inside:avoid}.colonnes{columns:2;font-size:13px}p{margin:6px 0;white-space:pre-line}h2{break-after:avoid}" +
        "@media(max-width:600px){.colonnes{columns:1}}@media print{body{margin:0 auto;font-size:13px}}";

    public static string EnHtml(ContenuBilan b)
    {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"fr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">")
            // Même si un nom de logiciel contenait du code, le navigateur ne l'exécuterait pas.
            .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">")
            .Append($"<title>Bilan d'intervention, {T(b.Pc)}</title><style>{Style}</style></head><body>\n");

        var dates = b.Debut.Date == b.Fin.Date ? $"le {b.Fin:dd/MM/yyyy}" : $"du {b.Debut:dd/MM/yyyy} au {b.Fin:dd/MM/yyyy}";
        html.Append($"<h1>Bilan d'intervention</h1>\n<p class=\"discret\">PC {T(b.Pc)}, {T(b.Windows)}. Intervention {dates}{(b.Intervenant.Length > 0 ? $", par {T(b.Intervenant)}" : "")}.</p>\n");

        html.Append("<h2>Problème et résultat</h2>\n");
        if (b.Probleme.Length > 0) html.Append($"<p>Problème signalé : {T(b.Probleme)}</p>\n");
        html.Append($"<p><span class=\"resultat {b.Resultat}\">{Texte(b.Resultat)}</span></p>\n");
        if (b.Remarques.Length > 0) html.Append($"<p>{T(b.Remarques)}</p>\n");

        if (b.Comparaison.Count > 0)
        {
            html.Append("<h2>Avant et après</h2>\n<table><tr><th>Mesure</th><th>Avant</th><th>Après</th><th>Évolution</th></tr>\n");
            foreach (var l in b.Comparaison) html.Append($"<tr><td>{T(l.Nom)}</td><td>{T(l.Avant)}</td><td>{T(l.Apres)}</td><td>{T(l.Texte)}</td></tr>\n");
            html.Append("</table>\n");
        }

        Liste("Actions effectuées", b.Actions);
        Liste("Logiciels retirés", b.Retires);
        if (b.ASurveiller is null) html.Append("<h2>Points à surveiller</h2>\n<p>La vérification finale n'a pas pu être effectuée.</p>\n");
        else if (b.ASurveiller.Count == 0) html.Append("<h2>Points à surveiller</h2>\n<p>Aucun point relevé par la vérification finale.</p>\n");
        else Liste("Points à surveiller", b.ASurveiller);
        Liste($"Réglages modifiés ({b.Reglages.Count})", b.Reglages, "Ces réglages peuvent être rétablis depuis l'Historique de DépannagePC.", "colonnes");

        return html.Append("</body></html>\n").ToString();

        void Liste(string titre, IReadOnlyList<string> lignes, string? note = null, string classe = "")
        {
            if (lignes.Count == 0) return;
            html.Append($"<h2>{T(titre)}</h2>\n");
            if (note is not null) html.Append($"<p class=\"discret\">{T(note)}</p>\n");
            html.Append($"<ul class=\"{classe}\">\n");
            foreach (var l in lignes) html.Append($"<li>{T(l)}</li>\n");
            html.Append("</ul>\n");
        }
    }

    /// <summary>Tout texte saisi ou lu sur le PC passe par ici.</summary>
    private static string T(string texte) => WebUtility.HtmlEncode(texte);
}
