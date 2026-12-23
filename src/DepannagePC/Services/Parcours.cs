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
    /// <summary>Ce qui a été fait pendant le parcours, en clair, pour le bilan.</summary>
    public List<string> Actions { get; set; } = new();
    public List<LogicielAReinstaller> AReinstaller { get; set; } = new();
    // Saisis dans l'écran Bilan.
    public Resultat Resultat { get; set; }
    public string Remarques { get; set; } = "";
    public string Intervenant { get; set; } = "";

    public EtatEtape Etat(string id) => Etats.GetValueOrDefault(id);
}

/// <summary>
/// Le parcours de remise en état, dans l'ordre de la méthode de Yokas : observer, retirer, alléger,
/// redémarrer, mettre à jour, réparer, vérifier. Il ne fait rien lui-même : il guide vers les écrans et retient l'avancement.
/// </summary>
public static class Parcours
{
    public const string Redemarrage = "redemarrer";

    public static readonly IReadOnlyList<Etape> Etapes = new Etape[]
    {
        new("observer", 1, "Observer",
            "Utilisez le PC quelques minutes et évaluez sa réactivité. Le diagnostic vérifie ensuite l'état du PC, le démarrage, la mémoire et le processeur au repos.",
            null, new EcranEtape("Lancer le diagnostic", "diagnostic")),
        new("retirer", 2, "Retirer les programmes problématiques",
            "Antivirus dont l'abonnement n'est pas payé, logiciels d'optimisation douteux, logiciels inutilisés.",
            "Windows intègre déjà un antivirus gratuit et léger. Un second antivirus consomme davantage de ressources sans améliorer nettement la protection.",
            new EcranEtape("Voir les logiciels", "logiciels")),
        new("demarrage", 3, "Alléger le démarrage",
            "Désactivez les logiciels non essentiels à l'allumage. Ils restent installés et s'ouvrent à la demande.",
            "À l'allumage, le PC doit déjà préparer Windows. Chaque logiciel lancé en même temps le ralentit. Avec moins de tâches au démarrage, il est disponible plus rapidement.",
            new EcranEtape("Voir le démarrage", "startup")),
        new("alleger", 4, "Alléger Windows et libérer de l'espace",
            "Retrait des éléments superflus selon le profil choisi, puis nettoyage des fichiers inutiles.",
            "Les applications et les réglages superflus ajoutés par Windows sont retirés. Vos documents ne sont pas modifiés.",
            new EcranEtape("Alléger Windows", "debloat"), new EcranEtape("Nettoyer les fichiers", "nettoyage")),
        new(Redemarrage, 5, "Redémarrer et comparer",
            "Après le redémarrage, ouvrez de nouveau DépannagePC pour comparer le PC avant et après.",
            null),
        new("reparer", 6, "Mettre à jour et réparer",
            "Installez les mises à jour de Windows et des logiciels. Si des problèmes persistent, réparez Windows. Vérifiez enfin qu'aucun pilote ne manque.",
            "Les mises à jour corrigent des failles de sécurité et des défauts. Elles sont installées maintenant, sur un PC allégé, pour partir d'une base saine.",
            new EcranEtape("Mettre à jour", "misesajour"), new EcranEtape("Réparer Windows", "repair"), new EcranEtape("Vérifier les pilotes", "pilotes")),
        new("reinstaller", 7, "Réinstaller les logiciels endommagés",
            "Si un logiciel plante ou refuse de s'ouvrir, désinstallez-le complètement, puis réinstallez-le. Passez cette étape si tous fonctionnent.",
            "Une réinstallation classique conserve souvent les fichiers endommagés. Le logiciel est donc retiré entièrement avant d'être réinstallé.",
            new EcranEtape("Voir les logiciels", "logiciels")),
        new("verifier", 8, "Vérifier et conclure",
            "Contrôlez avec l'utilisateur que le problème de départ est résolu, puis créez le bilan à lui remettre.",
            null, new EcranEtape("Faire le bilan", "bilan")),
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
