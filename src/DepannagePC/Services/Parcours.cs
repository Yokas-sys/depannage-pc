using System.IO;
using System.Text.Json;

namespace DepannagePC.Services;

public enum EtatEtape { AFaire, Faite, Passee }

public sealed record EcranEtape(string Texte, string Page);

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
    public DateTime? RedemarrageDemande { get; set; }
    /// <summary>Programmes présents au dernier contrôle, pour repérer ceux qui ont été retirés.</summary>
    public List<LogicielNote> Logiciels { get; set; } = new();
    public bool AntivirusPaye { get; set; }

    public EtatEtape Etat(string id) => Etats.GetValueOrDefault(id);
}

/// <summary>
/// Le parcours de remise d'équerre, dans l'ordre de la méthode de Yokas : observer, retirer, alléger,
/// redémarrer, constater. Il ne fait rien lui-même : il guide vers les écrans et retient l'avancement.
/// </summary>
public static class Parcours
{
    public const string Redemarrage = "redemarrer";

    public static readonly IReadOnlyList<Etape> Etapes = new Etape[]
    {
        new("observer", 1, "Observer",
            "Utilise le PC quelques minutes et note sa réactivité. Le diagnostic regarde le reste : santé du PC, démarrage, mémoire et processeur au repos.",
            null, new EcranEtape("Lancer le diagnostic", "diagnostic")),
        new("retirer", 2, "Retirer les programmes problématiques",
            "Antivirus dont l'abonnement n'est pas payé, faux accélérateurs, logiciels qui ne servent plus.",
            "Windows a déjà son antivirus, gratuit et léger. Un deuxième consomme plus sans mieux protéger.",
            new EcranEtape("Voir les logiciels", "logiciels")),
        new("demarrage", 3, "Alléger le démarrage",
            "Désactive les logiciels non essentiels à l'allumage. Ils restent installés et s'ouvrent quand on clique dessus.",
            "Un PC, c'est comme nous : gérer ses impôts au réveil, c'est bien plus dur qu'après sa petite routine du matin. Moins il a de choses à faire en s'allumant, plus il est disponible quand tu en as besoin.",
            new EcranEtape("Voir le démarrage", "startup")),
        new("alleger", 4, "Alléger Windows et faire de la place",
            "Débloat selon le profil choisi, puis nettoyage des fichiers qui stagnent.",
            "On enlève ce que Windows ajoute sans qu'on l'ait demandé. Tes documents ne sont pas touchés.",
            new EcranEtape("Alléger Windows", "debloat"), new EcranEtape("Nettoyer les fichiers", "nettoyage")),
        new(Redemarrage, 5, "Redémarrer et constater",
            "Après le redémarrage, rouvre DépannagePC : il compare le PC avant et après.",
            null),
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
        Enregistrer();
        Journal.Ecrire($"Parcours, étape « {id} » : {etat}");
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
