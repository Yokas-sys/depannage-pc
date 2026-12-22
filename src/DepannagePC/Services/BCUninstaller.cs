using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace DepannagePC.Services;

/// <summary>
/// BCUninstaller (Bulk Crap Uninstaller, licence Apache 2.0) : le désinstalleur que l'appli utilise au
/// lieu d'en écrire un moins bon. La version portable est téléchargée à la demande dans le dossier
/// protégé de l'appli ; rien n'est installé sur le PC et tout disparaît à la fin.
/// </summary>
public static class BCUninstaller
{
    // 6.2.0 et non 6.3 : la 6.3 portable n'existe qu'en .7z, format que Windows 10 et .NET n'ouvrent pas.
    private const string Version = "6.2.0";
    private const string Adresse = "https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/releases/download/v6.2/BCUninstaller_6.2.0_portable.zip";
    private const string Sha256 = "93F6C3543FDFFA02159967DECFB887E035B3904A7D9087F3E5D806BBF06C7B78";
    public const int TailleMo = 80;

    private static string DossierOutils => Path.Combine(Historique.Dossier, "Outils");
    private static string Dossier => Path.Combine(DossierOutils, "BCUninstaller-" + Version);
    private static string Exe => Path.Combine(Dossier, "win-x64", "BCUninstaller.exe");

    public static bool EstPret => File.Exists(Exe);

    /// <summary>Télécharge et prépare l'outil si besoin. <paramref name="progression"/> : pourcentage reçu.</summary>
    public static async Task PreparerAsync(IProgress<double>? progression = null, CancellationToken annulation = default)
    {
        Historique.Preparer();   // écarte aussi tout fichier déposé là par un autre que nous
        if (EstPret) return;
        var archive = await Telechargement.TelechargerAsync(Adresse, Sha256, "BCUninstaller.zip", progression, annulation);
        // Extraction à côté puis renommage : un arrêt en plein milieu ne laisse pas un outil à moitié copié.
        var provisoire = Path.Combine(DossierOutils, Guid.NewGuid().ToString("N"));
        try
        {
            await Task.Run(() =>
            {
                Directory.CreateDirectory(provisoire);
                using (var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true)) zip.ExtractToDirectory(provisoire);
                if (Directory.Exists(Dossier)) Directory.Delete(Dossier, recursive: true);
                Directory.Move(provisoire, Dossier);
            }, annulation);
        }
        finally
        {
            Telechargement.Supprimer(archive);
            if (Directory.Exists(provisoire)) Directory.Delete(provisoire, recursive: true);
        }
        if (!EstPret) throw new InvalidOperationException("BCUninstaller est incomplet après extraction.");
    }

    public static Process Ouvrir()
    {
        Journal.Ecrire("Ouverture de BCUninstaller " + Version);
        return Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Exe)! })
               ?? throw new InvalidOperationException("BCUninstaller ne s'est pas ouvert.");
    }

    /// <summary>Efface l'outil du PC. Sans effet s'il est encore ouvert : il partira la fois suivante.</summary>
    public static void Supprimer()
    {
        try { if (Directory.Exists(Dossier)) Directory.Delete(Dossier, recursive: true); }
        catch (Exception ex) { Journal.Ecrire("BCUninstaller n'a pas pu être effacé : " + ex.Message); }
    }
}
