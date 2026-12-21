using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class RepairPage : UserControl
{
    private CancellationTokenSource? _annulation;
    private int _debutDerniereLigne = -1;
    private bool _derniereEstProgression;

    private static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
    private static string Dism => Path.Combine(System32, "dism.exe");
    private static string Sfc => Path.Combine(System32, "sfc.exe");

    public RepairPage() => InitializeComponent();

    private record Etape(string Titre, string Fichier, string Arguments, Encoding Encodage);

    private static Etape EtapeDism(string titre, string option) =>
        new(titre, Dism, $"/Online /Cleanup-Image /{option}", ExecuteurCommande.EncodageOem);

    // SFC écrit en UTF-16 quand sa sortie est redirigée.
    private static Etape EtapeSfc() => new("SFC /scannow", Sfc, "/scannow", Encoding.Unicode);

    private void CheckHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM CheckHealth", "CheckHealth"));
    private void ScanHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM ScanHealth", "ScanHealth"));
    private void RestoreHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM RestoreHealth", "RestoreHealth"));
    private void Sfc_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeSfc());
    private void Composants_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM StartComponentCleanup", "StartComponentCleanup"));

    private void ToutReparer_Click(object s, RoutedEventArgs e) => _ = LancerAsync(
        EtapeDism("DISM CheckHealth", "CheckHealth"),
        EtapeDism("DISM RestoreHealth", "RestoreHealth"),
        EtapeSfc());

    private void Annuler_Click(object s, RoutedEventArgs e) => _annulation?.Cancel();

    private async Task LancerAsync(params Etape[] etapes)
    {
        if (_annulation is not null) return;
        _annulation = new CancellationTokenSource();
        Boutons.IsEnabled = false;
        BoutonAnnuler.IsEnabled = true;
        Sortie.Clear();
        _debutDerniereLigne = -1;

        try
        {
            for (var i = 0; i < etapes.Length; i++)
            {
                var etape = etapes[i];
                Statut.Text = $"Étape {i + 1}/{etapes.Length} : {etape.Titre} en cours...";
                Ajouter($"===== {etape.Titre} =====");
                var code = await ExecuteurCommande.ExecuterAsync(etape.Fichier, etape.Arguments, etape.Encodage,
                    ligne => Dispatcher.BeginInvoke(() => Ajouter(ligne)), _annulation.Token);
                Ajouter($"----- Terminé (code {code}) -----");
                Ajouter("");
                if (_annulation.IsCancellationRequested) { Statut.Text = "Annulé."; return; }
            }
            Statut.Text = "Terminé. Lis le résultat ci-dessous ; redémarre le PC si des réparations ont été faites.";
        }
        catch (Exception ex)
        {
            Ajouter("ERREUR : " + ex.Message);
            Statut.Text = "Erreur.";
            Journal.Ecrire("Erreur réparation : " + ex);
        }
        finally
        {
            SauvegarderSortie();
            _annulation.Dispose();
            _annulation = null;
            Boutons.IsEnabled = true;
            BoutonAnnuler.IsEnabled = false;
        }
    }

    /// <summary>Ajoute une ligne ; les lignes de progression (« 45 % ») remplacent la précédente.</summary>
    private void Ajouter(string ligne)
    {
        var estProgression = ligne.Contains('%') && ligne.Length < 120;
        if (estProgression && _derniereEstProgression && _debutDerniereLigne >= 0)
            Sortie.Text = Sortie.Text[.._debutDerniereLigne];
        _debutDerniereLigne = Sortie.Text.Length;
        _derniereEstProgression = estProgression;
        Sortie.AppendText(ligne + Environment.NewLine);
        Sortie.ScrollToEnd();
    }

    private void SauvegarderSortie()
    {
        try
        {
            var fichier = Path.Combine(Journal.Dossier, $"{Environment.MachineName}_reparation_{DateTime.Now:yyyy-MM-dd_HH-mm}.txt");
            File.WriteAllText(fichier, Sortie.Text);
            Journal.Ecrire("Sortie de réparation enregistrée : " + fichier);
        }
        catch { }
    }
}
