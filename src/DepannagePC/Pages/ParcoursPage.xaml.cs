using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Un outil d'une étape ouverte. Un seul est mis en avant : le prochain à utiliser.</summary>
public sealed record LigneOutil(Etape Etape, EcranEtape Outil, int Rang, bool Fait, bool Suivant)
{
    public string Marque => Fait ? "✓" : $"{Rang}";
    public string Couleur => Fait ? "#4ADE80" : "#C3C9D4";
    public string Bouton => Fait ? "Rouvrir" : !Suivant ? "Ouvrir" : Rang == 1 ? "Commencer" : "Continuer";
    public string NomBouton => $"{Bouton} : {Outil.Texte}";
    public string Fond => Suivant ? "#2563EB" : "#374151";
}

/// <summary>Une étape telle qu'elle s'affiche. <paramref name="suivi"/> est null avant de commencer.</summary>
public sealed class LigneEtape(Etape etape, SuiviParcours? suivi, bool ouverte, string resultat)
{
    private readonly EtatEtape etat = suivi?.Etat(etape.Id) ?? EtatEtape.AFaire;
    private readonly bool redemarrage = etape.Id == Parcours.Redemarrage;

    public Etape Etape => etape;
    public string TitreNumerote => $"{etape.Numero}. {etape.Titre}";
    public string Marque => etat switch { EtatEtape.Faite => "✓", EtatEtape.Passee => "–", _ => etape.Numero.ToString() };
    public string Couleur => etat == EtatEtape.Faite ? "#4ADE80" : "#C3C9D4";
    public string CouleurAvancement => etat switch { EtatEtape.Faite => "#4ADE80", EtatEtape.Passee => "#9CA3AF", _ => ouverte ? "#60A5FA" : "#3F3F4B" };
    public string Resultat => etat switch { EtatEtape.Faite => resultat.Length > 0 ? resultat : "fait", EtatEtape.Passee => "passée", _ => "" };
    public string ADire => $"« {etape.ADire} »";

    /// <summary>Titres de partie, au-dessus de la première étape et de celle qui suit le redémarrage.</summary>
    public string Entete => etape.Numero == 1 ? "AVANT LE REDÉMARRAGE" : "APRÈS LE REDÉMARRAGE";
    public Visibility EnteteVisible => Voir(etape.Numero == 1 || etape.Id == Parcours.Reparation);

    public Visibility Depliee => Voir(ouverte);
    public Visibility Repliee => Voir(!ouverte);
    /// <summary>Avant de commencer, chaque étape est résumée ; ensuite, seul le titre reste pour garder l'ensemble à l'écran.</summary>
    public Visibility ApercuVisible => Voir(suivi is null);
    public Visibility OuvrirVisible => Voir(suivi is not null);
    public string TexteOuvrir => etat == EtatEtape.AFaire ? "Ouvrir" : "Reprendre";
    public string NomOuvrir => $"{TexteOuvrir} l'étape {etape.Numero} : {etape.Titre}";

    public Visibility ADireVisible => Voir(etape.ADire is not null);
    public IEnumerable<LigneOutil> Outils => suivi is null ? []
        : etape.Ecrans.Select((o, i) => new LigneOutil(etape, o, i + 1, suivi.OutilFait(etape, o), o == suivi.OutilSuivant(etape)));

    // L'étape du redémarrage n'ouvre pas d'écran : elle a ses propres boutons.
    /// <summary>Un redémarrage imprévu (antivirus retiré, par exemple) permet déjà de comparer.</summary>
    public Visibility ComparerVisible => Voir(redemarrage && (suivi?.Apres is not null || Parcours.ARedemarreDepuis(suivi?.Avant?.Date)));
    public string TexteComparer => suivi?.Apres is null ? "Comparer avant et après" : "Mesurer de nouveau";
    public Visibility RedemarrerVisible => Voir(redemarrage && etat == EtatEtape.AFaire && !Parcours.ARedemarreDepuis(suivi?.RedemarrageDemande));
    /// <summary>La comparaison marque elle-même l'étape du redémarrage comme faite.</summary>
    public Visibility MarquerVisible => Voir(etat == EtatEtape.AFaire && !redemarrage);
    public Visibility PasserVisible => Voir(etat == EtatEtape.AFaire);

    private static Visibility Voir(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}

public partial class ParcoursPage : UserControl
{
    private bool _mesure;
    /// <summary>Étape ouverte à la main ; null pour suivre l'étape en cours.</summary>
    private string? _ouverte;

    public ParcoursPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (_mesure) return;
            _ouverte = null;   // de retour d'un outil, on reprend à l'étape en cours
            Afficher();
            _ = ProposerRedemarrageAsync();
            // Une fois la liste dessinée, l'étape en cours est amenée à l'écran : les étapes faites la repoussent vers le bas.
            Dispatcher.BeginInvoke(MontrerEtapeEnCours, System.Windows.Threading.DispatcherPriority.Loaded);
        };
    }

    private void MontrerEtapeEnCours()
    {
        if (Parcours.Courant is not { } c) return;
        var i = Parcours.Etapes.ToList().FindIndex(e => e.Id == (_ouverte ?? Parcours.EtapeEnCours(c)?.Id));
        if (i > 0) (Liste.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement)?.BringIntoView();
    }

    internal void Afficher()
    {
        var c = Parcours.Courant;
        PanneauDebut.Visibility = Voir(c is null);
        PanneauFin.Visibility = Voir(c is not null);
        ProblemeRappel.Visibility = Voir(c is { Probleme.Length: > 0 });
        ProblemeRappel.Text = c is null ? "" : "Problème décrit : " + c.Probleme;
        var ouverte = c is null ? null : _ouverte ?? Parcours.EtapeEnCours(c)?.Id;
        var historique = c is null ? [] : LireHistorique();
        var lignes = Parcours.Etapes.Select(e => new LigneEtape(e, c, e.Id == ouverte, c is null ? "" : Parcours.Resumer(e, c, historique))).ToList();
        Liste.ItemsSource = Avancement.ItemsSource = lignes;
        Avancement.Visibility = Voir(c is not null);
        AutomationProperties.SetName(Avancement, $"{lignes.Count(l => l.Marque == "✓")} étapes faites sur {lignes.Count}");
        Dialogues.AvertirTechnicien(PanneauTechnicien, TitreTechnicien, TexteTechnicien, c?.Technicien ?? []);
        if (c is null)
        {
            PanneauBilan.Visibility = PanneauRedemarrer.Visibility = Visibility.Collapsed;
            return;
        }

        if (c.Apres is null && Parcours.ARedemarreDepuis(c.RedemarrageDemande))
            Dire("Le PC a redémarré. Lancez la comparaison avant et après à l'étape 5.");
        AfficherBilan(c);
    }

    /// <summary>L'historique ne sert ici qu'aux résumés : illisible, il ne doit pas empêcher d'afficher le parcours.</summary>
    private static List<Changement> LireHistorique()
    {
        try { return Historique.Lire().ToList(); }
        catch (Exception ex)
        {
            Journal.Ecrire("Résumé des étapes : " + ex.Message);
            return new();
        }
    }

    /// <summary>Une mise à jour peut demander un second redémarrage, à faire avant de conclure.</summary>
    private async Task ProposerRedemarrageAsync()
    {
        var attendu = false;
        if (Parcours.Courant is { } c && c.Etat(Parcours.Reparation) == EtatEtape.Faite)
            try { attendu = await Task.Run(MisesAJourWindows.RedemarrageEnAttente); }
            catch (Exception ex) { Journal.Ecrire("Second redémarrage : " + ex.Message); }
        PanneauRedemarrer.Visibility = Voir(attendu);
    }

    private void AfficherBilan(SuiviParcours c)
    {
        PanneauBilan.Visibility = Voir(c is { Avant: not null, Apres: not null });
        if (c is not { Avant: { } avant, Apres: { } apres }) return;
        Comparaison.ItemsSource = Mesures.Comparer(avant, apres);
        var reserve = Mesures.Reserve(avant);
        Conclusion.Text = (reserve is null ? "" : reserve + "\n") +
                          (c.Probleme.Length > 0 ? $"Vérifiez maintenant avec l'utilisateur que le problème est résolu : « {c.Probleme} ». " : "Vérifiez maintenant avec l'utilisateur que le problème est résolu. ") +
                          "S'il persiste, poursuivez avec l'étape suivante.";
    }

    private static Visibility Voir(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void Dire(string texte)
    {
        Statut.Text = texte;
        Statut.Visibility = Voir(texte.Length > 0);
    }

    // ---------- Étapes ----------

    private void Ouvrir_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: LigneOutil o } && Window.GetWindow(this) is MainWindow fenetre) fenetre.OuvrirEtape(o.Etape, o.Outil.Page);
    }

    private void Terminee_Click(object s, RoutedEventArgs e) => Marquer(s, EtatEtape.Faite);
    private void Passer_Click(object s, RoutedEventArgs e) => Marquer(s, EtatEtape.Passee);

    /// <summary>Ouvre une étape sans changer son état : « Reprendre » permet de revoir une étape faite sans perdre son résultat.</summary>
    private void Deplier_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button { Tag: string id }) return;
        _ouverte = id;
        Afficher();
        Dispatcher.BeginInvoke(MontrerEtapeEnCours, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Marquer(object bouton, EtatEtape etat)
    {
        if (bouton is not Button { DataContext: LigneEtape l }) return;
        try { Parcours.Marquer(l.Etape.Id, etat); }
        catch (Exception ex) { Dire("L'avancement n'a pas pu être enregistré : " + ex.Message); }
        _ouverte = null;
        Afficher();
    }

    // ---------- Mesures ----------

    private async void Commencer_Click(object s, RoutedEventArgs e) => await MesurerAsync(BoutonCommencer, async progression =>
    {
        var avant = await Mesures.ReleverAsync(progression);
        var logiciels = await Task.Run(ProgrammesInstalles.Lister);
        Parcours.Commencer(Probleme.Text, avant, logiciels);
        Probleme.Clear();
        return "Mesure initiale enregistrée. Commencez par l'étape 1.";
    });

    private async void Comparer_Click(object s, RoutedEventArgs e) => await MesurerAsync((Button)s, async progression =>
    {
        if (Parcours.Courant is not { } c) return "";
        c.Apres = await Mesures.ReleverAsync(progression);
        // Un antivirus demande souvent un redémarrage pour finir de partir : c'est ici qu'on le voit.
        var retires = await Task.Run(() => RetraitLogiciels.Constater(ProgrammesInstalles.Lister()));
        Parcours.Marquer(Parcours.Redemarrage, EtatEtape.Faite);
        return "Comparaison terminée." + (retires.Count > 0 ? $" Retiré pendant le redémarrage : {string.Join(", ", retires)}." : "") + " " + await ProtectionAsync();
    });

    private static async Task<string> ProtectionAsync()
    {
        try { return Antivirus.ConstaterRelais(await Task.Run(Antivirus.Lire)); }
        catch (Exception ex)
        {
            Journal.Ecrire("Antivirus après redémarrage : " + ex.Message);
            return "L'état de l'antivirus n'a pas pu être lu : vérifiez-le dans la Sécurité Windows.";
        }
    }

    private async Task MesurerAsync(Button bouton, Func<IProgress<string>, Task<string>> action)
    {
        _mesure = true;
        bouton.IsEnabled = false;
        var message = "";
        try { message = await action(new Progress<string>(t => { if (_mesure) Dire(t); })); }
        catch (Exception ex)
        {
            Journal.Ecrire("Mesure du parcours : " + ex);
            message = "La mesure n'a pas abouti : " + ex.Message;
        }
        finally
        {
            _mesure = false;
            bouton.IsEnabled = true;
            Afficher();
            Dire(message);
        }
    }

    // ---------- Redémarrage et fin ----------

    private void Redemarrer_Click(object s, RoutedEventArgs e) => Dialogues.Redemarrer();

    private void Terminer_Click(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show("Terminer ce parcours ? L'avancement, la comparaison et le contenu du bilan seront effacés. Un bilan déjà enregistré est conservé.\n\nLes changements effectués sur le PC sont conservés et restent annulables depuis l'Historique.",
                "Terminer", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Parcours.Terminer();
        _ouverte = null;
        OutilPortable.ToutSupprimer();
        Dire("");
        Afficher();
    }
}
