using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace DepannagePC.Services;

/// <summary>
/// Lance une commande système (sfc, DISM...) et renvoie sa sortie ligne par ligne.
/// </summary>
public static class ExecuteurCommande
{
    static ExecuteurCommande()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Encodage console OEM (ex. 850 en français) utilisé par DISM.</summary>
    public static Encoding EncodageOem =>
        Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);

    public static async Task<int> ExecuterAsync(string fichier, string arguments, Encoding encodage,
        Action<string> surLigne, CancellationToken annulation,
        IReadOnlyDictionary<string, string>? environnement = null)
    {
        var info = new ProcessStartInfo(fichier, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = encodage,
            StandardErrorEncoding = encodage,
        };
        if (environnement is not null)
            foreach (var (cle, valeur) in environnement) info.Environment[cle] = valeur;

        Journal.Ecrire($"Commande : {fichier} {(arguments.Contains("-EncodedCommand") ? "(script PowerShell)" : arguments)}");
        using var processus = new Process { StartInfo = info };
        processus.Start();

        using var inscription = annulation.Register(() =>
        {
            try { if (!processus.HasExited) processus.Kill(entireProcessTree: true); } catch { }
        });

        var sortie = LireAsync(processus.StandardOutput, surLigne);
        var erreurs = LireAsync(processus.StandardError, surLigne);
        await Task.WhenAll(sortie, erreurs);
        await processus.WaitForExitAsync(CancellationToken.None);

        Journal.Ecrire($"Fin de {fichier} (code {processus.ExitCode}){(annulation.IsCancellationRequested ? " - annulé" : "")}");
        return processus.ExitCode;
    }

    private static async Task LireAsync(System.IO.StreamReader lecteur, Action<string> surLigne)
    {
        string? ligne;
        while ((ligne = await lecteur.ReadLineAsync()) is not null)
        {
            ligne = ligne.Replace("\0", "").TrimEnd();
            if (ligne.Length > 0) surLigne(ligne);
        }
    }
}
