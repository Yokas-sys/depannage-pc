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
        InfoMachine.Text = $"{Environment.MachineName}\n{System.Runtime.InteropServices.RuntimeInformation.OSDescription}";
        Menu.SelectedIndex = 0;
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

    protected override void OnClosed(EventArgs e)
    {
        foreach (var p in _pages.Values.OfType<IDisposable>()) p.Dispose();
        Capteurs.Partage.Dispose();
        base.OnClosed(e);
    }
}
