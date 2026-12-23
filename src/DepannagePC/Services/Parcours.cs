using System.IO;
using System.Text.Json;

namespace DepannagePC.Services;

public enum EtatEtape { AFaire, Faite, Passee }

public sealed record EcranEtape(string Texte, string Page, string Detail);

/// <summary>ADire : comment l'expliquer simplement au propriétaire du PC.</summary>
public sealed record Etape(string Id, int Numero, string Titre, string Quoi, string? ADire, params EcranEtape[] Ecrans);

/// <summary>Avancement d'un dépannage, enregistré sur le PC pour survivre au redémarrage.</summary>
public sealed class SuiviParcours
{
    public DateTime Debut { get; set; } = DateTime.Now;
    /// <summary>Le problème décrit par la personne, à revérifier à la fin.</summary>
    public string Probleme { get; set; } = "";
    public Dictionary<string, EtatEtape> Etats { get; set; } = new();
    public Mesure? Avant { get; set; }
    public Mesure? Apres { get; set; }
    /// <summary>Outils déjà utilisés dans une étape qui en compte plusieurs, sous la forme « étape/écran ».</summary>
    public HashSet<string> OutilsFaits { get; set; } = new();
    /// <summary>Conclusion du dernier diagnostic, affichée sur l'étape 1.</summary>
    public string Diagnostic { get; set; } = "";
    /// <summary>Signes relevés par le dernier diagnostic qui demandent l'avis d'un technicien.</summary>
    public List<string> Technicien { get; set; } = new();
    public DateTime? RedemarrageDemande { get; set; }
    /// <summary>Programmes présents au dernier contrôle, pour repérer ceux qui ont été retirés.</summary>
    public List<LogicielNote> Logiciels { get; set; } = new();
    public bool AntivirusPaye { get; set; }
    /// <summary>Ce qui a été fait pendant le parcours, en clair, pour le bilan.</summary>
    public List<string> Actions { get; set; } = new();
    public List<LogicielAReinstaller> AReinstaller { get; set; } = new();
    // Saisis dans l'écran Bilan.
    public Resultat Resultat { get; set; }
    public string Remarques { get; set; } = "";
    public string Intervenant { get; set; } = "";

    public EtatEtape Etat(string id) => Etats.GetValueOrDefault(id);
    public bool OutilFait(Etape etape, EcranEtape outil) => Etat(etape.Id) == EtatEtape.Faite || OutilsFaits.Contains($"{etape.Id}/{outil.Page}");
    /// <summary>Premier outil de l'étape encore à utiliser, ou null.</summary>
    public EcranEtape? OutilSuivant(Etape etape) => etape.Ecrans.FirstOrDefault(o => !OutilFait(etape, o));
}

/// <summary>
/// Le parcours de remise en état, dans l'ordre de la méthode de Yokas : observer, retirer, alléger,
/// redémarrer, mettre à jour, réparer, vérifier. Il ne fait rien lui-même : il guide vers les écrans et retient l'avancement.
/// </summary>
public static class Parcours
{
    public const string Redemarrage = "redemarrer", Reparation = "reparer";

    public static readonly IReadOnlyList<Etape> Etapes = new Etape[]
    {
        new("observer", 1, "Observer",
            "Utilisez le PC quelques minutes et évaluez sa réactivité, puis lancez le diagnostic.",
            null, new EcranEtape("Diagnostic", "diagnostic", "état général, disques, mémoire et démarrage")),
        new("retirer", 2, "Retirer les programmes problématiques",
            "Antivirus dont l'abonnement n'est pas payé, logiciels abandonnés ou inutilisés.",
            "Windows intègre déjà un antivirus gratuit. Si l'abonnement du vôtre n'est plus payé, mieux vaut utiliser celui de Windows, qui reste à jour.",
            new EcranEtape("Logiciels installés", "logiciels", "avis sur chaque logiciel et désinstallation")),
        new("demarrage", 3, "Alléger le démarrage",
            "Désactivez les logiciels non essentiels à l'allumage. Ils restent installés.",
            "À l'allumage, le PC prépare déjà Windows. Avec moins de logiciels lancés en même temps, il est disponible plus rapidement.",
            new EcranEtape("Programmes au démarrage", "startup", "à désactiver, sans désinstallation")),
        new("alleger", 4, "Alléger Windows et libérer de l'espace",
            "Moins d'éléments superflus et plus de place sur le disque.",
            "Je retire ce que Windows a ajouté et qui ne vous sert pas. Vos documents ne sont pas modifiés.",
            new EcranEtape("Alléger Windows", "debloat", "publicités, réglages et applications superflues"),
            new EcranEtape("Nettoyer les fichiers", "nettoyage", "fichiers temporaires et corbeille")),
        new(Redemarrage, 5, "Redémarrer et comparer",
            "Après le redémarrage, ouvrez de nouveau DépannagePC pour comparer le PC avant et après.",
            null),
        new(Reparation, 6, "Mettre à jour et réparer",
            "Installez les mises à jour, réparez Windows si des erreurs persistent, puis vérifiez les pilotes.",
            "Les mises à jour corrigent des failles de sécurité et des défauts. Je les installe maintenant, sur un PC déjà allégé.",
            new EcranEtape("Mises à jour", "misesajour", "Windows et logiciels"),
            new EcranEtape("Réparer Windows", "repair", "seulement en cas de plantages ou d'erreurs"),
            new EcranEtape("Pilotes", "pilotes", "matériel que Windows ne reconnaît pas")),
        new("reinstaller", 7, "Réinstaller les logiciels endommagés",
            "Seulement si un logiciel plante ou refuse de s'ouvrir. Sinon, passez cette étape.",
            "Une réinstallation simple conserve souvent les fichiers endommagés. Je retire donc le logiciel entièrement avant de le réinstaller.",
            new EcranEtape("Logiciels installés", "logiciels", "désinstallation complète, puis réinstallation")),
        new("verifier", 8, "Vérifier et conclure",
            "Contrôlez avec l'utilisateur que le problème de départ est résolu, puis créez le bilan à lui remettre.",
            null, new EcranEtape("Bilan de l'intervention", "bilan", "résultat, actions et points à surveiller")),
    };

    private static readonly object Verrou = new();
    private static SuiviParcours? _courant;
    private static string? _luDans;

    private static string Fichier => Path.Combine(Historique.Dossier, "parcours.json");

    /// <summary>Parcours en cours sur ce PC, ou null.</summary>
    public static SuiviParcours? Courant
    {
        get
        {
            lock (Verrou)
            {
                if (_luDans == Fichier) return _courant;
                _courant = Lire();
                _luDans = Fichier;
                return _courant;
            }
        }
    }

    private static SuiviParcours? Lire()
    {
        try
        {
            Historique.Preparer();
            if (!File.Exists(Fichier) || (Historique.ProtegerDossier && !DossierProtege.FichierDeConfiance(Fichier))) return null;
            return JsonSerializer.Deserialize<SuiviParcours>(File.ReadAllText(Fichier));
        }
        catch (Exception ex)
        {
            // Perdre l'avancement est gênant mais sans danger : les annulations sont dans l'historique.
            Journal.Ecrire("Parcours illisible, il faudra le recommencer : " + ex.Message);
            return null;
        }
    }

    public static SuiviParcours Commencer(string probleme, Mesure avant, IEnumerable<ProgrammeInstalle> logiciels)
    {
        var suivi = new SuiviParcours
        {
            Probleme = probleme.Trim(), Avant = avant,
            Logiciels = logiciels.Select(p => new LogicielNote(p.Nom, p.Site)).ToList(),
        };
        lock (Verrou) { _courant = suivi; _luDans = Fichier; }
        Enregistrer();
        Journal.Ecrire("Parcours commencé." + (suivi.Probleme.Length > 0 ? " Problème décrit : " + suivi.Probleme : ""));
        return suivi;
    }

    public static void Marquer(string id, EtatEtape etat)
    {
        if (Courant is not { } c) return;
        c.Etats[id] = etat;
        if (etat == EtatEtape.AFaire) c.OutilsFaits.RemoveWhere(o => o.StartsWith(id + "/", StringComparison.Ordinal));
        Enregistrer();
        Journal.Ecrire($"Parcours, étape « {id} » : {etat}");
    }

    /// <summary>La première étape ni faite ni passée, ou null à la fin du parcours.</summary>
    public static Etape? EtapeEnCours(SuiviParcours suivi) => Etapes.FirstOrDefault(e => suivi.Etat(e.Id) == EtatEtape.AFaire);

    /// <summary>Note l'outil comme utilisé et renvoie le suivant de la même étape. Après le dernier, l'étape est faite et le résultat est null.</summary>
    public static EcranEtape? TerminerOutil(Etape etape, string page)
    {
        if (Courant is not { } c) return null;
        c.OutilsFaits.Add($"{etape.Id}/{page}");
        if (c.OutilSuivant(etape) is { } suivant)
        {
            Enregistrer();
            return suivant;
        }
        Marquer(etape.Id, EtatEtape.Faite);
        return null;
    }

    /// <summary>Pendant une étape, une action qui appartient à une étape suivante est annoncée au lieu d'être proposée tout de suite.</summary>
    internal static ResultatDiagnostic Reporter(ResultatDiagnostic r, Etape etape)
    {
        if (r.Action is null || r.Corriger is not null) return r;
        var page = r.Page ?? r.Lien switch { WindowsAJour.PageMisesAJour => "misesajour", Services.Diagnostic.PageStockage => "nettoyage", _ => null };
        var prevue = Etapes.FirstOrDefault(e => e.Numero > etape.Numero && e.Ecrans.Any(o => o.Page == page));
        return prevue is null ? r : r with { Action = null, Detail = r.Niveau == Niveau.Ok ? r.Detail : $"{r.Detail} Prévu à l'étape {prevue.Numero}." };
    }

    /// <summary>Résultat d'une étape faite, en quelques mots. Vide quand il n'y a rien de sûr à dire.</summary>
    internal static string Resumer(Etape etape, SuiviParcours suivi, IEnumerable<Changement> historique)
    {
        var changements = historique.Where(c => c.Date >= suivi.Debut && !c.Annule).ToList();
        static string Compter(int n, string un, string plusieurs) => n switch { 0 => "", 1 => "1 " + un, _ => $"{n} {plusieurs}" };
        static string Joindre(params string[] morceaux) => string.Join(", ", morceaux.Where(m => m.Length > 0));
        switch (etape.Id)
        {
            case "observer": return suivi.Diagnostic;
            case "retirer":
                var retires = changements.Where(c => c.Type == Historique.TypeLogicielRetire).Select(c => c.Description[(c.Description.IndexOf(':') + 1)..].Trim()).Distinct().ToList();
                return retires.Count is 1 or 2 ? "Retiré : " + string.Join(", ", retires) : Compter(retires.Count, "", "logiciels retirés");
            case "demarrage":
                // Un programme désactivé puis réactivé ne compte pas : seul son dernier état est retenu.
                return Compter(changements.Where(c => c.Module == "Démarrage").GroupBy(c => c.Description[(c.Description.IndexOf(':') + 1)..])
                    .Count(g => g.Last().Description.StartsWith("Désactivé", StringComparison.Ordinal)), "programme désactivé", "programmes désactivés");
            case "alleger":
                return Joindre(Compter(changements.Where(c => c.Module == "Débloat").DistinctBy(c => c.Description).Count(), "élément allégé", "éléments allégés"),
                    suivi.Actions.LastOrDefault(a => a.StartsWith(Nettoyage.Note, StringComparison.Ordinal)) is { } n ? n[Nettoyage.Note.Length..] : "");
            case Redemarrage: return suivi.Apres is null ? "" : "comparaison ci-dessus";
            case Reparation:
                return Joindre(Compter(suivi.Actions.Count(a => a.StartsWith("Mise à jour installée", StringComparison.Ordinal)), "mise à jour installée", "mises à jour installées"),
                    Compter(suivi.Actions.Count(a => a.StartsWith("Pilote installé", StringComparison.Ordinal)), "pilote installé", "pilotes installés"));
            default: return "";
        }
    }

    /// <summary>Note une action pour le bilan. Sans effet hors parcours.</summary>
    public static void Noter(string action)
    {
        if (Courant is not { } c || c.Actions.Contains(action)) return;
        c.Actions.Add(action);
        Enregistrer();
    }

    public static void Enregistrer()
    {
        lock (Verrou)
            if (_courant is not null) Historique.EcrireFichier(Fichier, _courant);
    }

    /// <summary>Efface l'avancement. Les changements faits restent dans l'historique.</summary>
    public static void Terminer()
    {
        lock (Verrou)
        {
            _courant = null;
            _luDans = Fichier;
            try { File.Delete(Fichier); }
            catch (Exception ex) { Journal.Ecrire("Parcours non effacé : " + ex.Message); }
        }
        Journal.Ecrire("Parcours terminé.");
    }

    /// <summary>Vrai si le PC a redémarré depuis cette date. « Arrêter » puis rallumer ne compte pas quand le démarrage rapide est actif.</summary>
    public static bool ARedemarreDepuis(DateTime? date) =>
        date is { } d && DateTime.Now.AddMilliseconds(-Environment.TickCount64) > d;
}
