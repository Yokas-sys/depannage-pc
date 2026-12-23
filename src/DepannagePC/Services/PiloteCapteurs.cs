using System.IO;
using System.Text;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>
/// Installe le pilote PawnIO (signé par Microsoft, utilisé par LibreHardwareMonitor) sans fenêtre :
/// d'abord via winget, sinon en téléchargeant l'installeur officiel dont l'empreinte est vérifiée.
/// L'installation est notée dans l'historique et peut être annulée (désinstallation silencieuse).
/// </summary>
public static class PiloteCapteurs
{
    private const string IdWinget = "namazso.PawnIO";
    // Installeur officiel 2.2.0, empreinte reprise du manifeste winget (microsoft/winget-pkgs).
    private const string UrlInstalleur = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
    private const string Sha256Installeur = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
    private const string CleDesinstallation = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";

    public static bool EstInstalle => Capteurs.PawnIoInstalle;

    public sealed record Resultat(bool Ok, bool RedemarrageNecessaire, string Message);

    public static async Task<Resultat> InstallerAsync(Action<string> progression)
    {
        if (EstInstalle) return new(true, false, "PawnIO est déjà installé.");

        progression("Installation en cours...");
        var code = await Winget.ExecuterAsync($"install --id {IdWinget} -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity");
        if (!EstInstalle)
        {
            progression("Téléchargement de l'installeur officiel...");
            code = await InstallerDepuisGitHubAsync(progression);
        }

        if (!EstInstalle)
            return new(false, false, $"L'installation n'a pas abouti (code {code}). Vérifiez la connexion Internet et réessayez.");

        Historique.Ajouter(new Changement
        {
            Module = "Capteurs",
            Description = "Pilote PawnIO installé (lecture des températures)",
            Type = Historique.TypePiloteInstalle,
        });
        Capteurs.Partage.Reinitialiser();
        var redemarrage = code == 3010;
        return new(true, redemarrage, redemarrage
            ? "PawnIO est installé. Redémarrez le PC pour afficher toutes les températures."
            : "PawnIO est installé. Les températures du processeur et de la carte mère sont maintenant lisibles.");
    }

    private static async Task<int> InstallerDepuisGitHubAsync(Action<string> progression)
    {
        try
        {
            var installeur = await Telechargement.TelechargerAsync(UrlInstalleur, Sha256Installeur, "PawnIO_setup.exe");
            try
            {
                progression("Installation du pilote...");
                return await ExecuteurCommande.ExecuterAsync(installeur.Name, "-install -silent", Encoding.UTF8, _ => { }, CancellationToken.None);
            }
            finally { Telechargement.Supprimer(installeur); }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("PawnIO : installation directe impossible : " + ex.Message);
            return -3;
        }
    }

    /// <summary>Désinstallation silencieuse, appelée par l'annulation dans l'historique.</summary>
    public static async Task DesinstallerAsync()
    {
        if (!EstInstalle) return;
        // Sans le pilote, le service ne pourrait plus rendre les ventilateurs au BIOS.
        if (InstallationVentilateurs.Etat is not null)
            throw new InvalidOperationException("Ce pilote sert au réglage des ventilateurs. Rétablissez d'abord la gestion d'origine depuis l'écran Ventilateurs.");
        await Winget.ExecuterAsync($"uninstall --id {IdWinget} -e --silent --accept-source-agreements --disable-interactivity");
        if (!EstInstalle)
        {
            Capteurs.Partage.Reinitialiser();
            return;
        }

        // Repli : désinstalleur déclaré par PawnIO dans HKLM (clé réservée aux administrateurs).
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var cle = hklm.OpenSubKey(CleDesinstallation);
        var commande = cle?.GetValue("UninstallString") as string;
        var (exe, args) = Decouper(commande);
        if (exe is null || !File.Exists(exe) || !Path.GetFileName(exe).StartsWith("PawnIO", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Désinstalleur de PawnIO introuvable : retirez-le depuis Paramètres > Applications.");
        Capteurs.Partage.Reinitialiser();
        await ExecuteurCommande.ExecuterAsync(exe, (args + " -silent").Trim(), Encoding.UTF8, _ => { }, CancellationToken.None);
        if (EstInstalle)
            throw new InvalidOperationException("PawnIO n'a pas pu être désinstallé : retirez-le depuis Paramètres > Applications.");
    }

    private static (string? exe, string args) Decouper(string? commande)
    {
        if (string.IsNullOrWhiteSpace(commande)) return (null, "");
        commande = commande.Trim();
        if (commande.StartsWith('"'))
        {
            var fin = commande.IndexOf('"', 1);
            return fin < 0 ? (null, "") : (commande[1..fin], commande[(fin + 1)..].Trim());
        }
        var i = commande.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return i < 0 ? (null, "") : (commande[..(i + 4)], commande[(i + 4)..].Trim());
    }
}
