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

    private void Changer(bool activer)
    {
        var selection = Grille.SelectedItems.OfType<EntreeDemarrage>().ToList();
        if (selection.Count == 0) return;
        foreach (var entree in selection)
        {
            try { Demarrage.DefinirEtat(entree, activer); }
            catch (Exception ex) { MessageBox.Show($"« {entree.Nom} » : {ex.Message}"); }
        }
        Actualiser();
    }

    private void Desactiver_Click(object s, RoutedEventArgs e) => Changer(false);
    private void Activer_Click(object s, RoutedEventArgs e) => Changer(true);
    private void Actualiser_Click(object s, RoutedEventArgs e) => Actualiser();
}
