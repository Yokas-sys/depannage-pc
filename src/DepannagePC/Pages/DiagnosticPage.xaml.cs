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
            var resultats = await Diagnostic.LancerAsync();
            Liste.ItemsSource = resultats;
            var problemes = resultats.Count(r => r.Niveau == Niveau.Probleme);
            var attention = resultats.Count(r => r.Niveau == Niveau.Attention);
            Resume.Text = (problemes, attention) switch
            {
                (0, 0) => "Tout va bien. Rien à corriger sur ce PC.",
                (0, _) => $"Le PC va bien. {attention} point(s) à surveiller.",
                _ => $"{problemes} point(s) à corriger" + (attention > 0 ? $" et {attention} à surveiller." : "."),
            };
        }
        finally { BoutonRelancer.IsEnabled = true; }
    }

    private async void Relancer_Click(object s, RoutedEventArgs e) => await LancerAsync();

    private void Action_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { Tag: string page } && Window.GetWindow(this) is MainWindow fenetre)
            fenetre.Naviguer(page);
    }
}
