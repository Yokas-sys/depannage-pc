using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class StartupPage : UserControl
{
    public StartupPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Actualiser();
    }

    private void Actualiser()
    {
        try { Grille.ItemsSource = Demarrage.Lister(); }
        catch (Exception ex) { MessageBox.Show("Lecture impossible : " + ex.Message); }
    }

    private void Changer(bool activer) => Appliquer(Grille.SelectedItems.OfType<EntreeDemarrage>().ToList(), activer);

    private void Appliquer(List<EntreeDemarrage> selection, bool activer)
    {
        if (selection.Count == 0) return;
        var proteges = selection.Where(e => !e.Modifiable).ToList();
        if (!activer && proteges.Count > 0)
        {
            MessageBox.Show("Ignorés car protégés : " + string.Join(", ", proteges.Select(p => p.Nom)), "Programmes protégés");
            selection = selection.Except(proteges).ToList();
        }
        foreach (var entree in selection)
        {
            try { Demarrage.DefinirEtat(entree, activer); }
            catch (Exception ex) { MessageBox.Show($"« {entree.Nom} » : {ex.Message}"); }
        }
        Actualiser();
    }

    private void DesactiverRecommandes_Click(object s, RoutedEventArgs e)
    {
        var cibles = (Grille.ItemsSource as IEnumerable<EntreeDemarrage> ?? Enumerable.Empty<EntreeDemarrage>())
            .Where(x => x.Active && x.Classement == Classement.Recommande).ToList();
        if (cibles.Count == 0) { MessageBox.Show("Rien à désactiver : aucun programme « sans souci » n'est actif."); return; }
        var ok = MessageBox.Show("Désactiver au démarrage :\n\n" + string.Join("\n", cibles.Select(c => "• " + c.Nom)) +
            "\n\nCes programmes restent installés et utilisables. Tu peux tout annuler depuis l'Historique.",
            "Confirmer", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (ok == MessageBoxResult.OK) Appliquer(cibles, false);
    }

    private void Desactiver_Click(object s, RoutedEventArgs e) => Changer(false);
    private void Activer_Click(object s, RoutedEventArgs e) => Changer(true);
    private void Actualiser_Click(object s, RoutedEventArgs e) => Actualiser();
}
