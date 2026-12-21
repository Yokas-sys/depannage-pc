using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class LogPage : UserControl
{
    public LogPage() => InitializeComponent();

    public void Recharger()
    {
        Texte.Text = Journal.LireDuJour();
        Texte.ScrollToEnd();
    }

    private void Ouvrir_Click(object s, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Journal.Dossier}\"") { UseShellExecute = true });

    private void Actualiser_Click(object s, RoutedEventArgs e) => Recharger();
}
