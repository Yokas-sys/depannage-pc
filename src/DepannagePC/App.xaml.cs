using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using DepannagePC.Services;

namespace DepannagePC;

public partial class App : Application
{
    private Mutex? _instance;
    private bool _erreurAffichee;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Deux fenêtres écriraient dans le même historique : la seconde effacerait des annulations.
        if (!PremiereInstance())
        {
            if (!AfficherInstanceOuverte())
                MessageBox.Show("DépannagePC est déjà ouvert, peut-être dans la session d'une autre personne.", "DépannagePC");
            Environment.Exit(0);
        }
        DispatcherUnhandledException += OnUnhandled;
        TaskScheduler.UnobservedTaskException += (_, ev) =>
        {
            Journal.Ecrire("ERREUR de tâche non observée : " + ev.Exception);
            ev.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
            Journal.Ecrire("ERREUR fatale : " + ev.ExceptionObject);
        Journal.Ecrire("Démarrage de DépannagePC " + typeof(App).Assembly.GetName().Version);
        base.OnStartup(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Journal.Ecrire("ERREUR non gérée : " + e.Exception);
        e.Handled = true;
        // Une erreur qui se répète ne doit pas empiler les fenêtres : les suivantes vont au journal.
        if (_erreurAffichee) return;
        _erreurAffichee = true;
        try { MessageBox.Show(e.Exception.Message, "Erreur", MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { _erreurAffichee = false; }
    }

    private bool PremiereInstance()
    {
        try
        {
            _instance = new Mutex(false, @"Global\DepannagePC.Instance", out var nouvelle);
            return nouvelle;
        }
        catch (UnauthorizedAccessException) { return false; }   // ouverte par un autre compte
    }

    private static bool AfficherInstanceOuverte()
    {
        using var moi = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(moi.ProcessName))
            using (p)
            {
                if (p.Id == moi.Id || p.SessionId != moi.SessionId || p.MainWindowHandle == IntPtr.Zero) continue;
                if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);   // SW_RESTORE
                return SetForegroundWindow(p.MainWindowHandle);
            }
        return false;
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr fenetre);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr fenetre, int commande);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr fenetre);
}
