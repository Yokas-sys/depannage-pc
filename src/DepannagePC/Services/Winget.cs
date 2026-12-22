using System.IO;
using System.Text;

namespace DepannagePC.Services;

/// <summary>Appels à winget, le gestionnaire de paquets de Microsoft.</summary>
public static class Winget
{
    /// <summary>
    /// Chemin complet, jamais « winget » seul : Windows chercherait d'abord à côté de notre exe (clé USB,
    /// dossier Téléchargements), où un faux winget.exe serait lancé en administrateur.
    /// </summary>
    private static string Chemin => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");

    /// <summary>Retourne le code de sortie de winget, ou -1 s'il est absent.</summary>
    public static async Task<int> ExecuterAsync(string arguments)
    {
        if (!File.Exists(Chemin))
        {
            Journal.Ecrire("winget introuvable sur ce PC.");
            return -1;
        }
        try { return await ExecuteurCommande.ExecuterAsync(Chemin, arguments, Encoding.UTF8, _ => { }, CancellationToken.None); }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Journal.Ecrire("winget refuse de se lancer : " + ex.Message);
            return -1;
        }
    }
}
