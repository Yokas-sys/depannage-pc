using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace DepannagePC.Services;

/// <summary>
/// Outil reconnu, téléchargé à la demande dans le dossier protégé de l'application au lieu d'en écrire
/// un moins bon. Rien n'est installé sur le PC et tout disparaît à la fin du parcours.
/// </summary>
/// <param name="Sha256">Empreinte du fichier publié pour cette version : tout autre fichier est rejeté.</param>
/// <param name="Exe">Chemin dans l'archive ; le nom du fichier peut contenir « * ».</param>
/// <param name="Site">Page officielle, proposée si le téléchargement échoue.</param>
public sealed record OutilPortable(string Nom, string Version, string Adresse, string Sha256, int TailleMo, string Exe, string Site)
{
    /// <summary>Désinstalleur, licence Apache 2.0.</summary>
    // 6.2.0 et non 6.3 : la 6.3 portable n'existe qu'en .7z, format que Windows 10 et .NET n'ouvrent pas.
    public static readonly OutilPortable BCUninstaller = new("BCUninstaller", "6.2.0",
        "https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/releases/download/v6.2/BCUninstaller_6.2.0_portable.zip",
        "93F6C3543FDFFA02159967DECFB887E035B3904A7D9087F3E5D806BBF06C7B78", 80, @"win-x64\BCUninstaller.exe",
        "https://www.bcuninstaller.com/");

    /// <summary>Snappy Driver Installer Origin, licence GPLv3 : recherche de pilotes.</summary>
    public static readonly OutilPortable Snappy = new("Snappy Driver Installer", "2.0.10.898",
        "https://www.glenn.delahoy.com/downloads/sdio/SDIO_2.0.10.898.zip",
        "A1B8A52C453BE538457B9D3B74DEEFC5EDA22943E8B19C62A610E60AC8CEF6B1", 10, "SDIO_x64_R*.exe",
        "https://www.glenn.delahoy.com/snappy-driver-installer-origin/");

    private static string DossierOutils => Path.Combine(Historique.Dossier, "Outils");
    private string Dossier => Path.Combine(DossierOutils, $"{Nom}-{Version}");

    /// <summary>Emplacement de l'exe, ou null s'il n'est pas téléchargé.</summary>
    private string? Chemin
    {
        get
        {
            var dossier = Path.Combine(Dossier, Path.GetDirectoryName(Exe)!);
            return Directory.Exists(dossier) ? Directory.EnumerateFiles(dossier, Path.GetFileName(Exe)).FirstOrDefault() : null;
        }
    }

    public bool EstPret => Chemin is not null;

    /// <summary>Télécharge et prépare l'outil si besoin. <paramref name="progression"/> : pourcentage reçu.</summary>
    public async Task PreparerAsync(IProgress<double>? progression = null, CancellationToken annulation = default)
    {
        Historique.Preparer();   // écarte aussi tout fichier déposé là par un autre que nous
        if (EstPret) return;
        var archive = await Telechargement.TelechargerAsync(Adresse, Sha256, Nom + ".zip", progression, annulation);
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
        if (!EstPret) throw new InvalidOperationException(Nom + " est incomplet après extraction.");
    }

    public Process Ouvrir()
    {
        Journal.Ecrire($"Ouverture de {Nom} {Version}");
        var exe = Chemin ?? throw new InvalidOperationException(Nom + " n'est pas téléchargé.");
        return Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! })
               ?? throw new InvalidOperationException(Nom + " ne s'est pas ouvert.");
    }

    /// <summary>Efface tous les outils du PC, avec leurs téléchargements. Un outil encore ouvert partira la fois suivante.</summary>
    public static void ToutSupprimer()
    {
        try { if (Directory.Exists(DossierOutils)) Directory.Delete(DossierOutils, recursive: true); }
        catch (Exception ex) { Journal.Ecrire("Outils téléchargés non effacés : " + ex.Message); }
    }
}
