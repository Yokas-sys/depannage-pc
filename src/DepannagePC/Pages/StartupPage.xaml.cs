using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class StartupPage : UserControl
{
    public StartupPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await ActualiserAsync();
    }

    private async Task ActualiserAsync()
    {
        try { Grille.ItemsSource = await Task.Run(Demarrage.Lister); }
        catch (Exception ex) { MessageBox.Show("Lecture impossible : " + ex.Message); }
    }

    private async void Changer(bool activer) => await AppliquerAsync(Grille.SelectedItems.OfType<EntreeDemarrage>().ToList(), activer);

    private async Task AppliquerAsync(List<EntreeDemarrage> selection, bool activer)
    {
        if (selection.Count == 0) return;
        var proteges = selection.Where(e => !e.Modifiable).ToList();
        if (!activer && proteges.Count > 0)
        {
            MessageBox.Show("Ignorés car protégés : " + string.Join(", ", proteges.Select(p => p.Nom)), "Programmes protégés");
            selection = selection.Except(proteges).ToList();
        }
        var erreurs = new List<string>();
        var lance = await Operations.EssayerAsync(() => Task.Run(() =>
        {
            foreach (var entree in selection)
            {
                try { Demarrage.DefinirEtat(entree, activer); }
                catch (Exception ex) { erreurs.Add($"« {entree.Nom} » : {ex.Message}"); }
            }
        }));
        if (!lance) MessageBox.Show(Operations.MessageOccupe);
        if (erreurs.Count > 0) MessageBox.Show(string.Join("\n", erreurs), "Certains changements ont échoué");
        await ActualiserAsync();
    }

    private async void DesactiverRecommandes_Click(object s, RoutedEventArgs e)
    {
        var cibles = (Grille.ItemsSource as IEnumerable<EntreeDemarrage> ?? Enumerable.Empty<EntreeDemarrage>())
            .Where(x => x.Active && x.Classement == Classement.Recommande).ToList();
        if (cibles.Count == 0) { MessageBox.Show("Aucun programme non essentiel n'est actif au démarrage."); return; }
        var ok = MessageBox.Show("Désactiver au démarrage :\n\n" + string.Join("\n", cibles.Select(c => "• " + c.Nom)) +
            "\n\nCes programmes restent installés et utilisables. Ce changement peut être annulé depuis l'Historique.",
            "Confirmer", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (ok == MessageBoxResult.OK) await AppliquerAsync(cibles, false);
    }

    private void Details_Click(object s, RoutedEventArgs e) =>
        ColonneEmplacement.Visibility = ColonneCommande.Visibility = Details.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void Desactiver_Click(object s, RoutedEventArgs e) => Changer(false);
    private void Activer_Click(object s, RoutedEventArgs e) => Changer(true);
    private async void Actualiser_Click(object s, RoutedEventArgs e) => await ActualiserAsync();
}
