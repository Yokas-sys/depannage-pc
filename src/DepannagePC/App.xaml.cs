using System.Windows;
using System.Windows.Threading;
using DepannagePC.Services;

namespace DepannagePC;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandled;
        Journal.Ecrire("Démarrage de DépannagePC " + typeof(App).Assembly.GetName().Version);
        base.OnStartup(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Journal.Ecrire("ERREUR non gérée : " + e.Exception);
        MessageBox.Show(e.Exception.Message, "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
