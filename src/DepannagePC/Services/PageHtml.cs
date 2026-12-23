using System.Net;
using System.Text;

namespace DepannagePC.Services;

/// <summary>
/// Page web autonome et imprimable, commune au bilan et au rapport de diagnostic. Tout texte est protégé ici : un nom de
/// logiciel qui contiendrait du code s'affiche tel quel.
/// </summary>
public sealed class PageHtml
{
    // Fond clair et couleurs lisibles une fois imprimées en noir et blanc : le texte dit toujours la même chose que la couleur.
    private const string Style =
        "body{font:15px/1.5 'Segoe UI',Arial,sans-serif;color:#1f2937;max-width:800px;margin:32px auto;padding:0 24px}" +
        "h1{font-size:26px;margin:0 0 4px}h2{font-size:18px;margin:28px 0 8px;border-bottom:2px solid #2563eb;padding-bottom:4px}" +
        ".discret{color:#4b5563}.resultat{display:inline-block;padding:6px 14px;border:2px solid;border-radius:4px;font-weight:600}" +
        ".Resolu{color:#166534}.Partiel,.NonVerifie{color:#92400e}.Persiste{color:#b91c1c}" +
        "table{border-collapse:collapse;width:100%}th,td{text-align:left;vertical-align:top;padding:6px 10px;border-bottom:1px solid #d1d5db}tr{break-inside:avoid}" +
        "ul{margin:0;padding-left:22px}li{margin:3px 0;break-inside:avoid}.colonnes{columns:2;font-size:13px}p{margin:6px 0;white-space:pre-line}h2{break-after:avoid}" +
        "@media(max-width:600px){.colonnes{columns:1}}@media print{body{margin:0 auto;font-size:13px}}";

    private readonly StringBuilder _html = new();

    public PageHtml(string titre) => _html
        .Append("<!DOCTYPE html>\n<html lang=\"fr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">")
        // Seconde protection : même mal protégé, un code ne serait pas exécuté par le navigateur.
        .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">")
        .Append($"<title>{T(titre)}</title><style>{Style}</style></head><body>\n");

    public PageHtml Titre(string texte) => Ajouter($"<h1>{T(texte)}</h1>\n");
    public PageHtml Section(string texte) => Ajouter($"<h2>{T(texte)}</h2>\n");
    public PageHtml Paragraphe(string texte) => Ajouter($"<p>{T(texte)}</p>\n");
    public PageHtml Discret(string texte) => Ajouter($"<p class=\"discret\">{T(texte)}</p>\n");
    public PageHtml Verdict(Resultat resultat, string texte) => Ajouter($"<p><span class=\"resultat {resultat}\">{T(texte)}</span></p>\n");

    public PageHtml Tableau(string[] titres, IEnumerable<string[]> lignes)
    {
        _html.Append($"<table><tr>{string.Concat(titres.Select(t => $"<th>{T(t)}</th>"))}</tr>\n");
        foreach (var l in lignes) _html.Append($"<tr>{string.Concat(l.Select(c => $"<td>{T(c)}</td>"))}</tr>\n");
        return Ajouter("</table>\n");
    }

    public PageHtml Liste(IEnumerable<string> lignes, bool colonnes = false)
    {
        _html.Append($"<ul class=\"{(colonnes ? "colonnes" : "")}\">\n");
        foreach (var l in lignes) _html.Append($"<li>{T(l)}</li>\n");
        return Ajouter("</ul>\n");
    }

    public string Terminer() => Ajouter("</body></html>\n")._html.ToString();

    private PageHtml Ajouter(string html) { _html.Append(html); return this; }
    private static string T(string texte) => WebUtility.HtmlEncode(texte);
}
