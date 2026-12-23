using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Une étape telle qu'elle s'affiche, avec son avancement. <paramref name="suivi"/> est null avant de commencer.</summary>
public sealed class LigneEtape(Etape etape, SuiviParcours? suivi)
{
    /// <summary>Un bouton retient son étape : il est affiché dans une liste dans la liste.</summary>
    public sealed record Bouton(string Texte, string Page, Etape Etape);

    private readonly EtatEtape etat = suivi?.Etat(etape.Id) ?? EtatEtape.AFaire;
    private readonly bool redemarrage = etape.Id == Parcours.Redemarrage;

    public Etape Etape => etape;
    public string Marque => etat switch { EtatEtape.Faite => "✓", EtatEtape.Passee => "–", _ => etape.Numero.ToString() };
    public string Couleur => etat == EtatEtape.Faite ? "#4ADE80" : "#C3C9D4";
    public string EtatTexte => etat switch { EtatEtape.Faite => "  ·  fait", EtatEtape.Passee => "  ·  passé", _ => "" };
    public string ADire => $"À expliquer à l'utilisateur : « {etape.ADire} »";
    /// <summary>Une étape terminée se réduit à son titre : la suite reste visible sans faire défiler l'écran.</summary>
    public Visibility DetailVisible => Voir(etat == EtatEtape.AFaire);
    public Visibility ADireVisible => Voir(etat == EtatEtape.AFaire && etape.ADire is not null);
    public IEnumerable<Bouton> Boutons => etat == EtatEtape.AFaire ? etape.Ecrans.Select(e => new Bouton(e.Texte, e.Page, etape)) : [];
    public Visibility ActionsVisibles => Voir(suivi is not null);

    // L'étape du redémarrage n'ouvre pas d'écran : elle a ses propres boutons.
    /// <summary>Un redémarrage imprévu (antivirus retiré, par exemple) permet déjà de comparer.</summary>
    public Visibility ComparerVisible => Voir(redemarrage && (suivi?.Apres is not null || Parcours.ARedemarreDepuis(suivi?.Avant?.Date)));
    public string TexteComparer => suivi?.Apres is null ? "Comparer avant et après" : "Mesurer de nouveau";
    public Visibility RedemarrerVisible => Voir(redemarrage && etat == EtatEtape.AFaire && !Parcours.ARedemarreDepuis(suivi?.RedemarrageDemande));
    /// <summary>La comparaison marque elle-même l'étape du redémarrage comme faite.</summary>
    public Visibility MarquerVisible => Voir(etat == EtatEtape.AFaire && !redemarrage);
    public Visibility ReprendreVisible => Voir(etat == EtatEtape.Passee || etat == EtatEtape.Faite && !redemarrage);
    public Visibility PasserVisible => Voir(etat == EtatEtape.AFaire);

    private static Visibility Voir(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}

public partial class ParcoursPage : UserControl
{
    private bool _mesure;

    public ParcoursPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (_mesure) return;
            Afficher();
            // Une fois la liste dessinée, l'étape en cours est amenée à l'écran : les étapes faites la repoussent vers le bas.
            Dispatcher.BeginInvoke(MontrerEtapeEnCours, System.Windows.Threading.DispatcherPriority.Loaded);
        };
    }

    private void MontrerEtapeEnCours()
    {
        if (Parcours.Courant is not { } c) return;
        var i = Parcours.Etapes.ToList().FindIndex(e => c.Etat(e.Id) == EtatEtape.AFaire);
        if (i > 0) (Liste.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement)?.BringIntoView();
    }

    internal void Afficher()
    {
        var c = Parcours.Courant;
        PanneauDebut.Visibility = Voir(c is null);
        PanneauFin.Visibility = Voir(c is not null);
        ProblemeRappel.Visibility = Voir(c is { Probleme.Length: > 0 });
        ProblemeRappel.Text = c is null ? "" : "Problème décrit : " + c.Probleme;
        Liste.ItemsSource = Parcours.Etapes.Select(e => new LigneEtape(e, c)).ToList();
        if (c is null)
        {
            PanneauBilan.Visibility = Visibility.Collapsed;
            return;
        }

        if (c.Apres is null && Parcours.ARedemarreDepuis(c.RedemarrageDemande))
            Dire("Le PC a redémarré. La comparaison avant et après peut être lancée à l'étape 5.");
        AfficherBilan(c);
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
        if (s is Button { DataContext: LigneEtape.Bouton b } && Window.GetWindow(this) is MainWindow fenetre) fenetre.OuvrirEtape(b.Etape, b.Page);
    }

    private void Terminee_Click(object s, RoutedEventArgs e) => Marquer(s, EtatEtape.Faite);
    private void Passer_Click(object s, RoutedEventArgs e) => Marquer(s, EtatEtape.Passee);
    private void Reprendre_Click(object s, RoutedEventArgs e) => Marquer(s, EtatEtape.AFaire);

    private void Marquer(object bouton, EtatEtape etat)
    {
        if (bouton is not Button { DataContext: LigneEtape l }) return;
        try { Parcours.Marquer(l.Etape.Id, etat); }
        catch (Exception ex) { Dire("L'avancement n'a pas pu être enregistré : " + ex.Message); }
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
        OutilPortable.ToutSupprimer();
        Dire("");
        Afficher();
    }
}
