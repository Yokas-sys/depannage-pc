using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DepannagePC.Pages;
using DepannagePC.Services;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

/// <summary>Le diagnostic complet, tel que l'utilisateur le voit, sur le Windows qui lance les tests.</summary>
[Collection("Historique")]
public class EcranDiagnosticTests(ITestOutputHelper sortie)
{
    [Fact]
    public async Task DiagnosticComplet()
    {
        Historique.Dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));
        Historique.ProtegerDossier = false;
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var resultats = await Diagnostic.LancerAsync();
        sortie.WriteLine($"Durée : {chrono.Elapsed.TotalSeconds:0} s");
        foreach (var r in resultats) sortie.WriteLine($"[{r.Etiquette}] {r.Titre} | {r.Detail} | bouton : {r.Action ?? "aucun"}");
        Assert.True(resultats.Count >= 8);
        // Un bouton doit toujours mener quelque part.
        Assert.All(resultats.Where(r => r.Action is not null), r => Assert.True(r.Page is not null || r.Lien is not null || r.Corriger is not null));
    }

    [Fact]
    public void LEcranSAffiche()
    {
        Exception? erreur = null;
        var fil = new Thread(() =>
        {
            try
            {
                var appli = new App();
                appli.InitializeComponent();
                var page = new DiagnosticPage();
                var liste = (ItemsControl)page.FindName("Liste");
                liste.ItemsSource = new[]
                {
                    new ResultatDiagnostic(Niveau.Probleme, "Avec bouton", "Détail", "Corriger"),
                    new ResultatDiagnostic(Niveau.Info, "Sans bouton", "Détail"),
                };
                page.Measure(new Size(850, 650));
                page.Arrange(new Rect(0, 0, 850, 650));
                page.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
                var boutons = Enfants<Button>(liste).ToList();
                Assert.Equal(2, boutons.Count);
                Assert.Single(boutons, b => b.Visibility == Visibility.Visible);
                Assert.All(boutons, b => Assert.IsType<ResultatDiagnostic>(b.DataContext));
            }
            catch (Exception ex) { erreur = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        if (erreur is not null) ExceptionDispatchInfo.Capture(erreur).Throw();
    }

    private static IEnumerable<T> Enfants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var enfant = VisualTreeHelper.GetChild(parent, i);
            if (enfant is T trouve) yield return trouve;
            foreach (var plus in Enfants<T>(enfant)) yield return plus;
        }
    }
}
