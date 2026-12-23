using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class DiagnosticPage : UserControl
{
    private bool _lance;
    private List<ResultatDiagnostic> _resultats = new();

    public DiagnosticPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (!_lance) await LancerAsync(); };
    }

    private async Task LancerAsync()
    {
        _lance = true;
        BoutonRelancer.IsEnabled = BoutonRapport.IsEnabled = false;
        Resume.Text = "Analyse en cours...";
        Cartes.Resultats = null;
        try
        {
            var resultats = _resultats = await Diagnostic.LancerAsync(new Progress<string>(etape => { if (!BoutonRelancer.IsEnabled) Resume.Text = etape; }));
            Cartes.Resultats = resultats;
            var problemes = resultats.Count(r => r.Niveau == Niveau.Probleme);
            var attention = resultats.Count(r => r.Niveau == Niveau.Attention);
            Resume.Text = (problemes, attention) switch
            {
                (0, 0) when resultats.Any(r => r.Niveau == Niveau.Info) => "Aucun problème détecté parmi les points vérifiés.",
                (0, 0) => "Aucun problème détecté sur ce PC.",
                (0, _) => $"Aucun problème grave. {attention} point(s) à surveiller.",
                _ => $"{problemes} point(s) à corriger" + (attention > 0 ? $" et {attention} à surveiller." : "."),
            };
            BoutonRapport.IsEnabled = true;
        }
        finally { BoutonRelancer.IsEnabled = true; }
    }

    private async void Rapport_Click(object s, RoutedEventArgs e)
    {
        BoutonRapport.IsEnabled = false;
        try
        {
            var materiel = await Task.Run(Rapport.LireMateriel);
            Resume.Text = await Dialogues.EnregistrerPageAsync("Enregistrer le rapport", "Rapport", Rapport.EnHtml(Environment.MachineName, DateTime.Now, materiel, _resultats));
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Rapport : " + ex);
            Resume.Text = "Le rapport n'a pas pu être enregistré : " + ex.Message;
        }
        finally { BoutonRapport.IsEnabled = true; }
    }

    private async void Relancer_Click(object s, RoutedEventArgs e) => await LancerAsync();

    private async void Cartes_Corrige(object? s, EventArgs e) => await LancerAsync();
}
