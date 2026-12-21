using System.Diagnostics;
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
        Historique.Modifie += () => Dispatcher.BeginInvoke(Recharger);
    }

    public void Recharger() =>
        Grille.ItemsSource = Historique.Lire().OrderByDescending(c => c.Date).ToList();

    private async void Annuler_Click(object s, RoutedEventArgs e)
    {
        var selection = Grille.SelectedItems.OfType<Changement>().Where(c => !c.Annule)
            .OrderByDescending(c => c.Date).ToList();
        foreach (var c in selection)
        {
            try { await Historique.AnnulerGroupeAsync(c.Id); }
            catch (Exception ex) { MessageBox.Show($"{c.Description} : {ex.Message}", "Annulation impossible"); }
        }
        Recharger();
    }

    private async void ToutAnnuler_Click(object s, RoutedEventArgs e)
    {
        var actifs = Historique.Lire().Count(c => !c.Annule);
        if (actifs == 0) { MessageBox.Show("Rien à annuler."); return; }
        if (MessageBox.Show($"Annuler les {actifs} changement(s) actif(s) et revenir à l'état d'origine ?",
                "Tout annuler", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        var erreurs = await Historique.AnnulerToutAsync();
        Recharger();
        MessageBox.Show(erreurs.Count == 0 ? "Tout a été annulé. Un redémarrage peut être nécessaire pour certains réglages."
            : "Certaines annulations ont échoué :\n" + string.Join("\n", erreurs), "Tout annuler");
    }

    private void Journal_Click(object s, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Journal.Dossier}\"") { UseShellExecute = true });
}
