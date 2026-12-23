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
    /// <summary>Signes qui demandent l'avis d'un technicien.</summary>
    public IReadOnlyList<string> Technicien { get; init; } = [];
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
            Technicien = AvisTechnicien.Raisons(diagnostic ?? []),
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

    public static string EnHtml(ContenuBilan b)
    {
        var page = new PageHtml($"Bilan d'intervention, {b.Pc}");
        var dates = b.Debut.Date == b.Fin.Date ? $"le {b.Fin:dd/MM/yyyy}" : $"du {b.Debut:dd/MM/yyyy} au {b.Fin:dd/MM/yyyy}";
        page.Titre("Bilan d'intervention").Discret($"PC {b.Pc}, {b.Windows}. Intervention {dates}{(b.Intervenant.Length > 0 ? $", par {b.Intervenant}" : "")}.");

        page.Section("Problème et résultat");
        if (b.Probleme.Length > 0) page.Paragraphe("Problème signalé : " + b.Probleme);
        page.Verdict(b.Resultat, Texte(b.Resultat));
        if (b.Remarques.Length > 0) page.Paragraphe(b.Remarques);

        if (b.Comparaison.Count > 0)
            page.Section("Avant et après").Tableau(["Mesure", "Avant", "Après", "Évolution"], b.Comparaison.Select(l => new[] { l.Nom, l.Avant, l.Apres, l.Texte }));
        if (b.Actions.Count > 0) page.Section("Actions effectuées").Liste(b.Actions);
        if (b.Retires.Count > 0) page.Section("Logiciels retirés").Liste(b.Retires);

        page.Section("Points à surveiller");
        if (b.ASurveiller is null) page.Paragraphe("La vérification finale n'a pas pu être effectuée.");
        else if (b.ASurveiller.Count == 0) page.Paragraphe("Aucun point relevé par la vérification finale.");
        else page.Liste(b.ASurveiller);

        if (b.Technicien.Count > 0) page.Section(AvisTechnicien.Titre).Liste(b.Technicien).Paragraphe(AvisTechnicien.Conseil);
        else if (b.Resultat == Resultat.Persiste)
            page.Section(AvisTechnicien.Titre).Paragraphe("Le problème persiste malgré la remise en état de Windows et des logiciels. " + AvisTechnicien.Conseil);

        if (b.Reglages.Count > 0)
            page.Section($"Réglages modifiés ({b.Reglages.Count})").Discret("Ces réglages peuvent être rétablis depuis l'Historique de DépannagePC.").Liste(b.Reglages, colonnes: true);
        return page.Terminer();
    }
}
