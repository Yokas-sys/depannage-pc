using System.Runtime.CompilerServices;
using System.ServiceProcess;
using DepannagePC.Services;

namespace DepannagePC;

/// <summary>Point d'entrée : le même exe est l'application et, lancé par Windows avec un argument, le service des ventilateurs.</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] arguments)
    {
        if (arguments is [InstallationVentilateurs.Argument])
        {
            ServiceBase.Run(new ServiceVentilateurs());
            return;
        }
        OuvrirApplication();
    }

    /// <summary>À part : le service ne charge ainsi aucun composant d'affichage.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OuvrirApplication()
    {
        var application = new App();
        application.InitializeComponent();
        application.Run();
    }
}
