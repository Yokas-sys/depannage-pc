using System.Diagnostics;
using System.IO;

namespace DepannagePC.Services;

/// <summary>Ouvre une page web, une page des Paramètres ou un dossier.</summary>
public static class Liens
{
    /// <summary>Passe par l'Explorateur pour que le navigateur ne s'ouvre pas en administrateur.</summary>
    public static void Ouvrir(string adresse) => Process.Start(new ProcessStartInfo(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{adresse}\"") { UseShellExecute = false });

    /// <summary>
    /// Adresse web lue sur le PC (site de l'éditeur d'un logiciel, par exemple), ou null si ce n'est
    /// pas une vraie page web : un logiciel peut écrire n'importe quoi à cet endroit.
    /// </summary>
    public static string? AdresseWeb(string? texte) =>
        Uri.TryCreate(texte?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? u.AbsoluteUri : null;
}
