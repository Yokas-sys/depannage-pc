using System.IO;

namespace DepannagePC.Services;

/// <summary>
/// Journal des actions, écrit à côté de l'exe (dossier "Journaux") pour rester
/// portable sur clé USB. Repli sur %LOCALAPPDATA% si le dossier n'est pas inscriptible.
/// </summary>
public static class Journal
{
    private static readonly object Verrou = new();
    public static string Dossier { get; } = ChoisirDossier();
    public static string FichierDuJour => Path.Combine(Dossier, $"{Environment.MachineName}_{DateTime.Now:yyyy-MM-dd}.log");

    private static string ChoisirDossier()
    {
        foreach (var candidat in new[]
                 {
                     Path.Combine(AppContext.BaseDirectory, "Journaux"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DepannagePC", "Journaux")
                 })
        {
            try
            {
                Directory.CreateDirectory(candidat);
                var test = Path.Combine(candidat, ".test");
                File.WriteAllText(test, "");
                File.Delete(test);
                return candidat;
            }
            catch { /* essai suivant */ }
        }
        return Path.GetTempPath();
    }

    public static void Ecrire(string message)
    {
        var ligne = $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}";
        lock (Verrou)
        {
            try { File.AppendAllText(FichierDuJour, ligne); } catch { /* ne jamais planter pour un journal */ }
        }
    }

    public static string LireDuJour()
    {
        lock (Verrou)
        {
            return File.Exists(FichierDuJour) ? File.ReadAllText(FichierDuJour) : "(journal vide pour aujourd'hui)";
        }
    }
}
