using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Une étape telle qu'elle s'affiche, avec son avancement.</summary>
public sealed class LigneEtape(Etape etape, EtatEtape etat, bool enCours)
{
    /// <summary>Un bouton retient son étape : il est affiché dans une liste dans la liste.</summary>
    public sealed record Bouton(string Texte, string Page, Etape Etape);

    public Etape Etape => etape;
    public EtatEtape Etat => etat;
    public string Marque => etat switch { EtatEtape.Faite => "✓", EtatEtape.Passee => "–", _ => etape.Numero.ToString() };
    public string Couleur => etat == EtatEtape.Faite ? "#4ADE80" : "#C3C9D4";
    public string EtatTexte => etat switch { EtatEtape.Faite => "  ·  fait", EtatEtape.Passee => "  ·  passé", _ => "" };
    public string ADire => $"À expliquer à l'utilisateur : « {etape.ADire} »";
    public Visibility ADireVisible => Voir(etape.ADire is not null);
    public IEnumerable<Bouton> Boutons => etape.Ecrans.Select(e => new Bouton(e.Texte, e.Page, etape));
    /// <summary>Le redémarrage a ses propres boutons, en bas de l'écran.</summary>
    public Visibility ActionsVisibles => Voir(enCours && etape.Ecrans.Length > 0);
    public string TexteMarquer => etat == EtatEtape.AFaire ? "Étape terminée" : "Reprendre l'étape";
    public Visibility PasserVisible => Voir(etat == EtatEtape.AFaire);

    private static Visibility Voir(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}

public partial class ParcoursPage : UserControl
{
    private bool _mesure;

    public ParcoursPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { if (!_mesure) Afficher(); };
    }

    internal void Afficher()
    {
        var c = Parcours.Courant;
        PanneauDebut.Visibility = Voir(c is null);
        PanneauFin.Visibility = Voir(c is not null);
        ProblemeRappel.Visibility = Voir(c is { Probleme.Length: > 0 });
        ProblemeRappel.Text = c is null ? "" : "Problème décrit : " + c.Probleme;
        Liste.ItemsSource = Parcours.Etapes.Select(e => new LigneEtape(e, c?.Etat(e.Id) ?? EtatEtape.AFaire, c is not null)).ToList();
        if (c is null)
        {
            PanneauBilan.Visibility = Visibility.Collapsed;
            return;
        }

        // Un redémarrage imprévu (antivirus retiré, par exemple) permet déjà de comparer, sans obliger à s'arrêter là.
        var peutComparer = c.Apres is null && Parcours.ARedemarreDepuis(c.Avant?.Date);
        var termine = Parcours.ARedemarreDepuis(c.RedemarrageDemande);
        BoutonRedemarrer.Visibility = Voir(c.Apres is null && !termine);
        BoutonConstater.Visibility = Voir(peutComparer);
        if (peutComparer && termine) Dire("Le PC a redémarré. La comparaison avant et après peut être lancée.");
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
                          "S'il persiste, poursuivez avec « Réparer Windows » dans la boîte à outils.";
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

    private void Marquer_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: LigneEtape l }) Marquer(l.Etape.Id, l.Etat == EtatEtape.AFaire ? EtatEtape.Faite : EtatEtape.AFaire);
    }

    private void Passer_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: LigneEtape l }) Marquer(l.Etape.Id, EtatEtape.Passee);
    }

    private void Marquer(string id, EtatEtape etat)
    {
        try { Parcours.Marquer(id, etat); }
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

    private async void Constater_Click(object s, RoutedEventArgs e) => await MesurerAsync(BoutonConstater, async progression =>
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

    private void Redemarrer_Click(object s, RoutedEventArgs e)
    {
        if (Parcours.Courant is not { } c) return;
        if (Operations.EnCours) { MessageBox.Show(Operations.MessageOccupe); return; }
        if (MessageBox.Show("Enregistrez et fermez les documents ouverts, puis validez.\n\nAprès le redémarrage, ouvrez de nouveau DépannagePC : le parcours reprendra ici et comparera le PC avant et après.",
                "Redémarrer le PC", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        try
        {
            c.RedemarrageDemande = DateTime.Now;
            Parcours.Enregistrer();
            // Sans /f : Windows laisse un programme retenir le redémarrage si un document n'est pas enregistré.
            using var _ = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
                { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception ex) { MessageBox.Show("Redémarrez le PC depuis le menu Démarrer.\n\n" + ex.Message, "Redémarrage"); }
    }

    private void Terminer_Click(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show("Terminer ce parcours ? L'avancement et la comparaison seront effacés.\n\nLes changements effectués sur le PC sont conservés et restent annulables depuis l'Historique.",
                "Terminer", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Parcours.Terminer();
        BCUninstaller.Supprimer();
        Dire("");
        Afficher();
    }
}
