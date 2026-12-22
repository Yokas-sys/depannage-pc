using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class DiagnosticPage : UserControl
{
    private bool _lance;

    public DiagnosticPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (!_lance) await LancerAsync(); };
    }

    private async Task LancerAsync()
    {
        _lance = true;
        BoutonRelancer.IsEnabled = false;
        Resume.Text = "Analyse en cours...";
        Liste.ItemsSource = null;
        try
        {
            var resultats = await Diagnostic.LancerAsync(new Progress<string>(etape => { if (!BoutonRelancer.IsEnabled) Resume.Text = etape; }));
            Liste.ItemsSource = resultats;
            var problemes = resultats.Count(r => r.Niveau == Niveau.Probleme);
            var attention = resultats.Count(r => r.Niveau == Niveau.Attention);
            Resume.Text = (problemes, attention) switch
            {
                (0, 0) when resultats.Any(r => r.Niveau == Niveau.Info) => "Aucun problème détecté parmi les points vérifiés.",
                (0, 0) => "Aucun problème détecté sur ce PC.",
                (0, _) => $"Aucun problème grave. {attention} point(s) à surveiller.",
                _ => $"{problemes} point(s) à corriger" + (attention > 0 ? $" et {attention} à surveiller." : "."),
            };
        }
        finally { BoutonRelancer.IsEnabled = true; }
    }

    private async void Relancer_Click(object s, RoutedEventArgs e) => await LancerAsync();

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
        BoutonRelancer.IsEnabled = false;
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
        finally
        {
            BoutonRelancer.IsEnabled = true;
            bouton.IsEnabled = !corrige;
        }
        if (corrige) await LancerAsync();
    }
}
