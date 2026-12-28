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
        Loaded += async (_, _) =>
        {
            if (!_lance) await LancerAsync();
            else if (BoutonRelancer.IsEnabled) AfficherCartes();   // les actions proposées dépendent de l'étape en cours
        };
    }

    private async Task LancerAsync()
    {
        _lance = true;
        BoutonRelancer.IsEnabled = BoutonRapport.IsEnabled = false;
        Resume.Text = "Analyse en cours...";
        Cartes.Resultats = null;
        PanneauTechnicien.Visibility = Visibility.Collapsed;
        try
        {
            var resultats = _resultats = await Diagnostic.LancerAsync(new Progress<string>(etape => { if (!BoutonRelancer.IsEnabled) Resume.Text = etape; }));
            AfficherCartes();
            var raisons = AvisTechnicien.Raisons(resultats);
            Dialogues.AvertirTechnicien(PanneauTechnicien, TitreTechnicien, TexteTechnicien, raisons);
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
            Retenir(problemes, attention, raisons);
        }
        finally { BoutonRelancer.IsEnabled = true; }
    }

    /// <summary>Pendant le parcours, une action prévue plus tard est annoncée avec son étape au lieu d'être proposée maintenant.</summary>
    private void AfficherCartes()
    {
        var etape = (Window.GetWindow(this) as MainWindow)?.EtapeOuverte;
        Cartes.Resultats = etape is null ? _resultats : _resultats.Select(r => Parcours.Reporter(r, etape)).ToList();
    }

    /// <summary>Garde la conclusion pour l'écran du parcours. Un échec d'enregistrement ne doit pas masquer le diagnostic.</summary>
    private static void Retenir(int problemes, int attention, List<string> raisons)
    {
        if (Parcours.Courant is not { } c) return;
        c.Technicien = raisons;
        c.Diagnostic = (problemes, attention) switch
        {
            (0, 0) => "aucun problème détecté",
            (0, _) => $"{attention} point(s) à surveiller",
            _ => $"{problemes} point(s) à corriger",
        };
        try { Parcours.Enregistrer(); }
        catch (Exception ex) { Journal.Ecrire("Conclusion du diagnostic non enregistrée : " + ex.Message); }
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
