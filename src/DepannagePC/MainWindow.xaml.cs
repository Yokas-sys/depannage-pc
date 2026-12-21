using System.Windows;
using System.Windows.Controls;
using DepannagePC.Pages;
using DepannagePC.Services;

namespace DepannagePC;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();

    public MainWindow()
    {
        InitializeComponent();
        var machine = $"{Environment.MachineName}\n{System.Runtime.InteropServices.RuntimeInformation.OSDescription}";
        InfoMachine.Text = machine;
        Menu.SelectedIndex = 0;
        Loaded += async (_, _) =>
        {
            // Sur un PC d'entreprise hors réseau, Windows peut mettre plusieurs secondes à donner le nom du compte.
            var compte = await Task.Run(() => Utilisateur.Nom);
            InfoMachine.Text = $"{machine}\nCompte visé : {compte}";
            if (Utilisateur.EstAutreCompte)
                MessageBox.Show(
                    $"La session ouverte est celle de {Utilisateur.Nom}, mais DépannagePC a été lancé avec le compte {Utilisateur.NomCompteExecution}.\n\n" +
                    $"Les réglages et le démarrage s'appliquent bien à {Utilisateur.Nom}. Le retrait d'applis est désactivé, " +
                    "car Windows ne permettrait pas de les réinstaller depuis ce compte.",
                    "Compte de la session", MessageBoxButton.OK, MessageBoxImage.Information);
        };
    }

    private void Menu_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Menu.SelectedItem is not ListBoxItem { Tag: string tag }) return;
        if (!_pages.TryGetValue(tag, out var page))
        {
            page = tag switch
            {
                "diagnostic" => new DiagnosticPage(),
                "dashboard" => new DashboardPage(),
                "repair" => new RepairPage(),
                "startup" => new StartupPage(),
                "debloat" => new DebloatPage(),
                "history" => new HistoriquePage(),
                "log" => new LogPage(),
                _ => throw new InvalidOperationException(tag)
            };
            _pages[tag] = page;
        }
        if (page is LogPage log) log.Recharger();
        Contenu.Content = page;
    }

    public void Naviguer(string tag)
    {
        Menu.SelectedItem = Menu.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == tag);
    }

    private async void PointRestauration_Click(object sender, RoutedEventArgs e)
    {
        var bouton = (Button)sender;
        bouton.IsEnabled = false;
        try
        {
            var (ok, message) = await Securite.CreerPointRestaurationAsync("DépannagePC - manuel");
            MessageBox.Show(message, "Point de restauration", MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { bouton.IsEnabled = true; }
    }

    /// <summary>Fermer en pleine modification laisserait un changement fait mais absent de l'Historique.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (Operations.EnCours && MessageBox.Show(
                "Une opération est en cours. Si tu fermes maintenant, elle peut rester à moitié faite et ne plus être annulable.\n\nFermer quand même ?",
                "Opération en cours", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var p in _pages.Values.OfType<IDisposable>()) p.Dispose();
        Capteurs.Partage.Dispose();
        base.OnClosed(e);
    }
}
