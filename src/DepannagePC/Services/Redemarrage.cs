using System.Diagnostics;
using System.IO;

namespace DepannagePC.Services;

/// <summary>Redémarrage du PC, noté dans le parcours pour reprendre au bon endroit.</summary>
public static class Redemarrage
{
    public static void Lancer()
    {
        if (Parcours.Courant is { } c)
        {
            c.RedemarrageDemande = DateTime.Now;
            Parcours.Enregistrer();
        }
        // Sans /f : Windows laisse un programme retenir le redémarrage si un document n'est pas enregistré.
        using var _ = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
            { UseShellExecute = false, CreateNoWindow = true });
    }
}
