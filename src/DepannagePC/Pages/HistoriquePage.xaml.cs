using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class HistoriquePage : UserControl
{
    public HistoriquePage()
    {
        InitializeComponent();
        Loaded += (_, _) => Recharger();
        // Une optimisation enregistre des dizaines de changements d'affilée : une seule relecture suffit.
        Historique.Modifie += () => Dispatcher.BeginInvoke(() => { if (IsLoaded) Recharger(); });
    }

    private bool _lecture, _aRelire;

    public async void Recharger()
    {
        if (_lecture) { _aRelire = true; return; }
        _lecture = true;
        try
        {
            do
            {
                _aRelire = false;
                Afficher(await Task.Run(() => Historique.Lire().OrderByDescending(c => c.Date).ToList()));
            } while (_aRelire);
        }
        finally { _lecture = false; }
    }

    private void Afficher(List<Changement> liste)
    {
        Grille.ItemsSource = liste;
        Alerte.Text = Historique.Probleme ?? "";
        Alerte.Visibility = Historique.Probleme is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task ExecuterAsync(Func<Task> action)
    {
        Boutons.IsEnabled = false;
        try
        {
            if (!await Operations.EssayerAsync(action)) MessageBox.Show(Operations.MessageOccupe);
        }
        finally
        {
            Boutons.IsEnabled = true;
            Recharger();
        }
    }

    private async void Annuler_Click(object s, RoutedEventArgs e)
    {
        var lignes = Grille.SelectedItems.OfType<Changement>().ToList();
        var selection = lignes.Where(c => !c.Annule && c.Annulable).OrderByDescending(c => c.Date).ToList();
        AiderAReinstaller(lignes.Where(c => !c.Annulable).ToList());
        if (selection.Count == 0) return;
        await ExecuterAsync(async () =>
        {
            foreach (var c in selection)
            {
                try { await Historique.AnnulerGroupeAsync(c.Id); }
                catch (ConflitAnnulationException ex)
                {
                    if (DemanderForcage(ex.Message))
                    {
                        try { await Historique.AnnulerGroupeAsync(c.Id, forcer: true); }
                        catch (Exception ex2) { MessageBox.Show($"{c.Description} : {ex2.Message}", "Annulation impossible"); }
                    }
                }
                catch (Exception ex) { MessageBox.Show($"{c.Description} :\n{ex.Message}", "Annulation impossible"); }
            }
        });
    }

    /// <summary>Un logiciel désinstallé ne revient pas tout seul : on propose le site de son éditeur, s'il est connu.</summary>
    private static void AiderAReinstaller(List<Changement> logiciels)
    {
        foreach (var c in logiciels)
        {
            var site = Liens.AdresseWeb(c.Donnees.GetValueOrDefault("site"));
            if (site is null)
                MessageBox.Show($"{c.Description}\n\nUne désinstallation ne peut pas être annulée. Réinstallez ce logiciel depuis le site de son éditeur.", "Réinstaller");
            else if (MessageBox.Show($"{c.Description}\n\nUne désinstallation ne peut pas être annulée. Ouvrir le site de l'éditeur pour le réinstaller ?\n{site}",
                         "Réinstaller", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                Liens.Ouvrir(site);
        }
    }

    private static bool DemanderForcage(string detail) =>
        MessageBox.Show(detail + "\n\nRétablir malgré tout la valeur d'origine ? La modification effectuée depuis sera perdue.",
            "Valeur modifiée depuis", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    private async void ToutAnnuler_Click(object s, RoutedEventArgs e)
    {
        var liste = Historique.Lire().Where(c => !c.Annule && c.Annulable).ToList();
        var actifs = liste.Count;
        if (actifs == 0) { MessageBox.Show(Historique.Probleme ?? "Rien à annuler."); return; }
        if (MessageBox.Show($"Annuler les {actifs} changement(s) actif(s) et revenir à l'état d'origine ? Les logiciels désinstallés ne seront pas réinstallés." +
                (liste.Any(c => c.Type == Historique.TypeLogicielInstalle) ? "\n\nLes logiciels installés depuis l'écran « Installer des logiciels » seront désinstallés." : ""),
                "Tout annuler", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        await ExecuterAsync(async () =>
        {
            var resultat = await Historique.AnnulerToutAsync();
            if (resultat.Conflits.Count > 0 && DemanderForcage(
                    $"{resultat.Conflits.Count} réglage(s) ont été modifiés depuis par Windows, par l'utilisateur ou par un autre réglage :\n" +
                    string.Join("\n", resultat.Conflits.Select(c => "• " + c.Description).Distinct().Take(15))))
            {
                foreach (var c in resultat.Conflits)
                {
                    try { await Historique.AnnulerAsync(c.Id, forcer: true); }
                    catch (Exception ex) { resultat.Erreurs.Add($"{c.Description} : {ex.Message}"); }
                }
            }
            MessageBox.Show(resultat.Erreurs.Count == 0
                    ? "Annulation terminée. Un redémarrage peut être nécessaire pour certains réglages."
                    : "Certaines annulations ont échoué :\n" + string.Join("\n", resultat.Erreurs), "Tout annuler");
        });
    }

    private void Journal_Click(object s, RoutedEventArgs e) =>
        Liens.Ouvrir(Journal.Dossier);
}
