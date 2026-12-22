using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DepannagePC.Services;

/// <summary>
/// Suppression sûre dans un dossier où n'importe quel programme peut écrire. L'appli est administrateur :
/// si un programme malveillant remplace un sous-dossier de Temp par un lien vers C:\Windows entre le
/// moment où on liste et celui où on supprime, une suppression par chemin effacerait Windows. On ouvre
/// donc l'élément, on demande à Windows où il se trouve vraiment, et on supprime cet élément ouvert-là.
/// </summary>
internal static class FichiersProteges
{
    /// <summary>Supprime un fichier ou un dossier vide. Faux s'il est utilisé, refusé ou situé hors de la racine.</summary>
    public static bool Supprimer(string chemin, string racine)
    {
        using var element = CreateFile(chemin, Suppression | LectureAttributs, ToutPartage, IntPtr.Zero, OuvrirExistant, SansSuivreLesLiens | Dossiers, IntPtr.Zero);
        if (element.IsInvalid || CheminReel(element) is not { } reel) return false;
        var prefixe = @"\\?\" + racine.TrimEnd('\\') + "\\";
        if (!reel.StartsWith(prefixe, StringComparison.OrdinalIgnoreCase)) return false;
        byte oui = 1;
        return SetFileInformationByHandle(element, InfoSuppression, ref oui, 1);
    }

    private static string? CheminReel(SafeFileHandle element)
    {
        var tampon = new StringBuilder(1024);
        var longueur = GetFinalPathNameByHandle(element, tampon, tampon.Capacity, 0);
        if (longueur > tampon.Capacity)
        {
            tampon = new StringBuilder(longueur + 1);
            longueur = GetFinalPathNameByHandle(element, tampon, tampon.Capacity, 0);
        }
        return longueur > 0 && longueur < tampon.Capacity ? tampon.ToString() : null;
    }

    private const uint Suppression = 0x00010000, LectureAttributs = 0x80, ToutPartage = 7, OuvrirExistant = 3;
    private const uint SansSuivreLesLiens = 0x00200000, Dossiers = 0x02000000;
    private const int InfoSuppression = 4;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string nom, uint acces, uint partage, IntPtr securite, uint creation, uint options, IntPtr modele);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
    private static extern int GetFinalPathNameByHandle(SafeFileHandle fichier, StringBuilder chemin, int taille, uint options);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle fichier, int classe, ref byte information, int taille);
}
