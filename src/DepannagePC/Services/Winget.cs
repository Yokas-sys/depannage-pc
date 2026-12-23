using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace DepannagePC.Services;

/// <summary>Une ligne d'un tableau de winget. <paramref name="Disponible"/> est vide quand rien de plus récent n'existe.</summary>
public sealed record PaquetWinget(string Nom, string Id, string Version, string Disponible)
{
    /// <summary>
    /// Passage de la version 3 à la 4, par exemple : peut demander une nouvelle licence ou convertir des
    /// données. Au-delà de 20, le numéro change à chaque parution (navigateurs, 7-Zip) et ne dit rien.
    /// </summary>
    public bool VersionMajeure => Majeure(Version) is { } avant and < 20 && Majeure(Disponible) > avant;

    private static int? Majeure(string version) => int.TryParse(version.TrimStart('<', ' ', 'v').Split('.')[0], out var n) ? n : null;
}

/// <summary>Appels à winget, le gestionnaire de paquets de Microsoft.</summary>
public static class Winget
{
    /// <summary>
    /// Chemin complet, jamais « winget » seul : Windows chercherait d'abord à côté de notre exe (clé USB,
    /// dossier Téléchargements), où un faux winget.exe serait lancé en administrateur.
    /// </summary>
    private static string Chemin => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");

    private const int Absent = -1;
    // Codes documentés par Microsoft (winget-cli, returnCodes.md).
    private const int AucunPaquet = unchecked((int)0x8A150014);
    private const int AucuneMiseAJour = unchecked((int)0x8A15002B);

    /// <summary>Réussites qui demandent un redémarrage pour se terminer.</summary>
    private static readonly int[] FinAuRedemarrage = { unchecked((int)0x8A150109), unchecked((int)0x8A15010B) };

    /// <summary>
    /// Limité au catalogue public de Microsoft : le Store demande un compte et ses propres conditions.
    /// </summary>
    private const string Communs = "--source winget --accept-source-agreements --disable-interactivity";
    private const string Installation = "--silent --accept-package-agreements " + Communs;

    /// <summary>Retourne le code de sortie de winget, ou -1 s'il est absent.</summary>
    public static async Task<int> ExecuterAsync(string arguments, Action<string>? surLigne = null)
    {
        if (!File.Exists(Chemin))
        {
            Journal.Ecrire("winget introuvable sur ce PC.");
            return Absent;
        }
        try { return await ExecuteurCommande.ExecuterAsync(Chemin, arguments, Encoding.UTF8, surLigne ?? (_ => { }), CancellationToken.None); }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Journal.Ecrire("winget refuse de se lancer : " + ex.Message);
            return Absent;
        }
    }

    // ---------- Mises à jour ----------

    /// <summary>Logiciels pour lesquels une version plus récente existe. winget lui-même vient en dernier : se mettre à jour le ferme.</summary>
    public static async Task<List<PaquetWinget>> ListerMisesAJourAsync() =>
        (await LireTableauAsync("upgrade " + Communs)).Where(p => p.Disponible.Length > 0)
            .OrderBy(p => p.Id == "Microsoft.AppInstaller").ThenBy(p => p.Nom, StringComparer.CurrentCultureIgnoreCase).ToList();

    public static Task<int> MettreAJourAsync(PaquetWinget paquet) =>
        ExecuterAsync($"upgrade {Viser(paquet.Id)} {Installation}");

    // ---------- Réinstallation ----------

    /// <summary>Identifiant d'un logiciel installé, d'après son nom ; null s'il est absent du catalogue ou ambigu.</summary>
    public static async Task<string?> TrouverIdAsync(string nom)
    {
        try { return ChoisirId(nom, await LireTableauAsync("list " + Communs)); }
        catch (InvalidOperationException ex)
        {
            Journal.Ecrire($"Identifiant winget de « {nom} » : {ex.Message}");
            return null;
        }
    }

    internal static string? ChoisirId(string nom, IEnumerable<PaquetWinget> installes)
    {
        var ids = installes.Where(p => p.Nom.EndsWith('…')
                ? nom.StartsWith(p.Nom.TrimEnd('…'), StringComparison.OrdinalIgnoreCase)
                : nom.Equals(p.Nom, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Id).Distinct().ToList();
        return ids.Count == 1 ? ids[0] : null;
    }

    /// <summary>
    /// Installe la dernière version. Si l'application tourne avec un autre compte que celui de la session,
    /// l'installation vise tout le PC : sinon le logiciel irait dans le mauvais compte.
    /// </summary>
    public static Task<int> InstallerAsync(string id) =>
        ExecuterAsync($"install {Viser(id)}{(Utilisateur.EstAutreCompte ? " --scope machine" : "")} {Installation}");

    /// <summary>« --source » ne s'applique pas à une désinstallation : le programme est cherché sur le PC.</summary>
    public static Task<int> DesinstallerAsync(string id) =>
        ExecuterAsync($"uninstall {Viser(id)} --silent --accept-source-agreements --disable-interactivity");

    /// <summary>Identifiants des logiciels présents que winget reconnaît.</summary>
    public static async Task<List<string>> ListerIdsInstallesAsync() => (await LireTableauAsync("list " + Communs)).Select(p => p.Id).ToList();

    internal static bool Contient(IEnumerable<string> ids, string id) =>
        ids.Any(i => i.EndsWith('…') ? id.StartsWith(i.TrimEnd('…'), StringComparison.OrdinalIgnoreCase) : id.Equals(i, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Identifiant raccourci par winget dans son tableau : recherche par le début, sans « -e ». Si plusieurs logiciels correspondent,
    /// winget refuse au lieu de choisir.
    /// </summary>
    private static string Viser(string id) => id.EndsWith('…') ? $"--id \"{id.TrimEnd('…')}\"" : $"--id \"{id}\" -e";

    private static async Task<List<PaquetWinget>> LireTableauAsync(string arguments)
    {
        var lignes = new List<string>();
        var code = await ExecuterAsync(arguments, l => { lock (lignes) lignes.Add(l); });
        if (code is AucunPaquet or AucuneMiseAJour) return new();
        if (code != 0) throw new InvalidOperationException(Expliquer(code));
        return Interpreter(lignes);
    }

    /// <summary>
    /// winget n'a pas de sortie structurée. Le tableau est lu d'après la position des titres, dont
    /// l'ordre (nom, identifiant, version, disponible, source) est le même dans toutes les langues.
    /// Seul le premier tableau compte : le second liste des logiciels qui se mettent à jour eux-mêmes.
    /// </summary>
    internal static List<PaquetWinget> Interpreter(IReadOnlyList<string> lignes)
    {
        var paquets = new List<PaquetWinget>();
        var trait = lignes.ToList().FindIndex(l => l.Length > 10 && l.All(c => c == '-'));
        if (trait < 1) return paquets;
        var debuts = Regex.Matches(lignes[trait - 1], @"\S+").Select(m => m.Index).ToArray();
        if (debuts.Length < 3) return paquets;

        foreach (var ligne in lignes.Skip(trait + 1))
        {
            // Une phrase (« 5 mises à niveau disponibles. ») marque la fin du tableau.
            if (ligne[^1] is '.' or ':') break;
            string Colonne(int i) => i >= debuts.Length || debuts[i] >= ligne.Length ? ""
                : ligne[debuts[i]..(i + 1 < debuts.Length ? Math.Min(debuts[i + 1], ligne.Length) : ligne.Length)].Trim();
            var p = new PaquetWinget(Colonne(0), Colonne(1), Colonne(2), debuts.Length > 3 ? Colonne(3) : "");
            // Un nom en chinois ou en japonais décale les colonnes : la ligne est ignorée plutôt que mal lue.
            if (Regex.IsMatch(p.Id, @"^[\w.+\-]+…?$") && p.Version.Length > 0) paquets.Add(p);
        }
        return paquets;
    }

    // ---------- Résultats ----------

    public static bool Reussi(int code) => code == 0 || DemandeRedemarrage(code);
    public static bool EstAbsent(int code) => code == AucunPaquet;
    public static bool DemandeRedemarrage(int code) => FinAuRedemarrage.Contains(code);

    /// <summary>Cause d'un échec, en clair, avec ce qu'il faut faire.</summary>
    internal static string Expliquer(int code) => code == Absent
        ? "winget, l'outil de Microsoft qui met à jour les logiciels, est absent de ce PC. Installez « Programme d'installation d'application » depuis le Microsoft Store."
        : unchecked((uint)code) switch
        {
            0x8A150101 or 0x8A150103 or 0x8A150111 => "Le logiciel est ouvert : fermez-le, puis réessayez.",
            0x8A150102 => "Une autre installation est en cours : réessayez dans quelques minutes.",
            0x8A15010A => "Redémarrez le PC, puis réessayez.",
            0x8A150105 => "Espace disque insuffisant.",
            0x8A150008 or 0x8A150107 => "Téléchargement impossible : vérifiez la connexion Internet.",
            0x8A150011 => "Le fichier de l'éditeur ne correspond pas à celui attendu : il a été rejeté par sécurité. Réessayez dans quelques jours.",
            0x8A15010C => "Installation annulée.",
            0x8A15010F => "Installation bloquée par l'organisation qui gère ce PC.",
            0x8A150056 or 0x8A150114 or 0x8A15002B => "Ce logiciel doit être mis à jour depuis son propre menu ou depuis le site de l'éditeur.",
            0x8A150014 or 0x8A150016 => "Logiciel non reconnu : utilisez le site de l'éditeur.",
            0x8A15000F or 0x8A150015 => "Le catalogue de winget est inaccessible : vérifiez la connexion Internet.",
            _ => $"L'installation a échoué (code 0x{code:X8}).",
        };
}
