using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Liste de résultats, chacun avec son bouton : corriger, ouvrir une page de Windows ou aller à un écran.</summary>
public partial class CartesDiagnostic : UserControl
{
    public CartesDiagnostic() => InitializeComponent();

    /// <summary>Une correction a réussi : l'écran peut relancer ses vérifications.</summary>
    public event EventHandler? Corrige;

    public IEnumerable<ResultatDiagnostic>? Resultats { set => Liste.ItemsSource = value; }

    private async void Action_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button { DataContext: ResultatDiagnostic r } bouton) return;
        if (r.Corriger is not null) await CorrigerAsync(r, bouton);
        else if (r.Lien is not null)
        {
            try { Liens.Ouvrir(r.Lien); }
            catch (Exception ex) { MessageBox.Show($"Cette page n'a pas pu s'ouvrir. Adresse à saisir dans le navigateur : {r.Lien}\n\n{ex.Message}"); }
        }
        else if (r.Page is not null && Window.GetWindow(this) is MainWindow fenetre) fenetre.Naviguer(r.Page);
    }

    private async Task CorrigerAsync(ResultatDiagnostic r, Button bouton)
    {
        if (MessageBox.Show(r.Confirmation + "\n\nCe changement pourra être annulé depuis l'Historique.", r.Titre,
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        bouton.IsEnabled = false;
        var corrige = false;
        try
        {
            string? message = null;
            if (!await Operations.EssayerAsync(async () => message = await r.Corriger!()))
            {
                MessageBox.Show(Operations.MessageOccupe);
                return;
            }
            corrige = true;
            MessageBox.Show(message, r.Titre, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Journal.Ecrire($"Correction « {r.Titre} » : {ex.Message}");
            MessageBox.Show(ex.Message, "Correction impossible", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { bouton.IsEnabled = !corrige; }
        if (corrige) Corrige?.Invoke(this, EventArgs.Empty);
    }
}
