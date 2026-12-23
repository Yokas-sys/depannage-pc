using System.ComponentModel;
using System.IO;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>Trace d'un logiciel qui n'est plus sur le PC. <paramref name="Valeur"/> est null quand toute la clé est un reste.</summary>
public sealed record ResteRegistre(string Nom, string Categorie, string FichierAbsent, RegistryHive Ruche, string Cle, string? Valeur) : INotifyPropertyChanged
{
    private bool _selectionne = true;
    public bool Selectionne
    {
        get => _selectionne;
        set { if (_selectionne == value) return; _selectionne = value; PropertyChanged?.Invoke(this, new(nameof(Selectionne))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Emplacement => $@"{(Ruche == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE" : "HKEY_USERS")}\{Cle}";
}

/// <summary>
/// Restes laissés dans le registre par des logiciels désinstallés. Recherche volontairement étroite : une
/// entrée n'est proposée que si elle désigne un fichier dont l'absence est certaine. Nettoyer le reste du
/// registre n'accélère pas Windows et peut empêcher un logiciel de s'ouvrir.
/// </summary>
public static class RestesRegistre
{
    private const string Module = "Registre";
    private const string Courante = @"\Microsoft\Windows\CurrentVersion\";
    private const string Desinstallation = "Uninstall", Raccourcis = "App Paths", Demarrage = "Run";

    /// <summary>Vue 64 bits, puis logiciels 32 bits. Pour l'utilisateur, la clé 32 bits n'existe pas.</summary>
    private static IEnumerable<(RegistryHive Ruche, string Racine)> Racines(string partie)
    {
        yield return (RegistryHive.LocalMachine, "SOFTWARE" + Courante + partie);
        yield return (RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node" + Courante + partie);
        yield return (RegistryHive.Users, Utilisateur.Sid + @"\Software" + Courante + partie);
    }

    // ---------- Recherche ----------

    public static List<ResteRegistre> Chercher()
    {
        var restes = new List<ResteRegistre>();
        ParcourirCles(Desinstallation, (k, nom, ruche, chemin) =>
        {
            var fichier = DesinstalleurAbsent(n => k.GetValue(n) as string, k.GetValue("WindowsInstaller") is 1, EstAbsent, Directory.Exists);
            if (fichier is not null) restes.Add(new((k.GetValue("DisplayName") as string)!.Trim(), "Liste des logiciels installés", fichier, ruche, chemin, null));
        });
        ParcourirCles(Raccourcis, (k, nom, ruche, chemin) =>
        {
            if (Programme(k.GetValue(null) as string) is { } fichier && EstAbsent(fichier)) restes.Add(new(nom, "Raccourci d'ouverture", fichier, ruche, chemin, null));
        });
        foreach (var (ruche, racine) in Racines(Demarrage))
        {
            using var k = Base(ruche).OpenSubKey(racine);
            foreach (var nom in k?.GetValueNames().Where(n => n.Length > 0) ?? [])
                if (Programme(k!.GetValue(nom) as string) is { } fichier && EstAbsent(fichier)) restes.Add(new(nom, "Lancement au démarrage", fichier, ruche, racine, nom));
        }
        // Sur Windows 64 bits, certaines clés 32 bits sont la même clé vue deux fois.
        return restes.DistinctBy(r => (r.Nom, r.FichierAbsent, r.Categorie, r.Ruche)).OrderBy(r => r.Categorie).ThenBy(r => r.Nom, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static RegistryKey Base(RegistryHive ruche) => RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);

    private static void ParcourirCles(string partie, Action<RegistryKey, string, RegistryHive, string> examiner)
    {
        foreach (var (ruche, racine) in Racines(partie))
        {
            using var parent = Base(ruche).OpenSubKey(racine);
            foreach (var nom in parent?.GetSubKeyNames() ?? [])
            {
                try
                {
                    using var k = parent!.OpenSubKey(nom);
                    if (k is not null) examiner(k, nom, ruche, racine + "\\" + nom);
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { /* clé verrouillée par un antivirus */ }
            }
        }
    }

    /// <summary>
    /// Désinstalleur disparu d'un logiciel lui aussi disparu, sinon null. Tout doute conserve l'entrée :
    /// logiciel géré par Windows Installer, composant masqué, dossier d'installation encore présent.
    /// </summary>
    internal static string? DesinstalleurAbsent(Func<string, string?> valeur, bool windowsInstaller, Func<string, bool> estAbsent, Func<string, bool> dossierExiste)
    {
        if (windowsInstaller || string.IsNullOrWhiteSpace(valeur("DisplayName"))) return null;
        if (Programme(valeur("UninstallString")) is not { } fichier || !estAbsent(fichier)) return null;
        var dossier = valeur("InstallLocation")?.Trim('"', ' ');
        return !string.IsNullOrEmpty(dossier) && dossierExiste(dossier) || Programme(valeur("DisplayIcon")?.Split(',')[0]) is { } icone && !estAbsent(icone) ? null : fichier;
    }

    /// <summary>
    /// Chemin complet du programme lancé par une commande, ou null dès qu'il n'est pas certain
    /// (commande courte comme « rundll32 », variable inconnue, chemin sans guillemets ambigu).
    /// </summary>
    internal static string? Programme(string? commande)
    {
        commande = Environment.ExpandEnvironmentVariables(commande ?? "").Trim();
        string chemin;
        if (commande.StartsWith('"'))
        {
            var fin = commande.IndexOf('"', 1);
            if (fin < 0) return null;
            chemin = commande[1..fin];
        }
        else
        {
            var fin = commande.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (fin < 0) return null;
            chemin = commande[..(fin + 4)];
        }
        return chemin.Length > 3 && char.IsAsciiLetter(chemin[0]) && chemin[1] == ':' && chemin[2] == '\\' && !chemin.Contains('%')
               && chemin.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? chemin : null;
    }

    /// <summary>Vrai si le fichier manque sur un disque interne présent. Une clé USB débranchée ne prouve rien.</summary>
    private static bool EstAbsent(string fichier)
    {
        try
        {
            var disque = new DriveInfo(fichier[..3]);
            if (disque.DriveType != DriveType.Fixed || !disque.IsReady) return false;
            File.GetAttributes(fichier);
            return false;
        }
        // File.Exists répondrait « absent » aussi pour un dossier dont l'accès est refusé.
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    // ---------- Retrait ----------

    /// <summary>Sauvegarde puis retire l'entrée. L'annulation la remet à l'identique.</summary>
    public static async Task RetirerAsync(ResteRegistre r, string groupe)
    {
        if (!EstReste(r.Ruche, r.Cle, r.Valeur)) throw new InvalidOperationException("Emplacement non prévu : entrée conservée.");
        // Le logiciel a pu être réinstallé depuis la recherche.
        if (!EstAbsent(r.FichierAbsent)) throw new InvalidOperationException("Le logiciel est de nouveau présent : entrée conservée.");
        var description = $"Reste retiré : {r.Nom} ({r.Categorie.ToLowerInvariant()})";
        if (r.Valeur is { } valeur) Historique.SupprimerValeurRegistre(Module, description, r.Ruche, r.Cle, valeur, groupe);
        else await Historique.SupprimerCleRegistreAsync(Module, description, r.Emplacement, groupe);
    }

    /// <summary>Valeurs « Run », pour la liste blanche de l'annulation (voir <see cref="Historique"/>). Le nom de la valeur est libre.</summary>
    public static bool EstOperationConnue(RegistryHive ruche, string cle, string nom) => EstReste(ruche, cle, nom);

    /// <summary>
    /// Vrai pour les seuls emplacements que cet écran modifie : une sous-clé directe de Uninstall ou App Paths, ou
    /// une valeur de Run. Une clé parente, commune à tous les logiciels, est toujours refusée.
    /// </summary>
    internal static bool EstReste(RegistryHive ruche, string cle, string? valeur)
    {
        if (ruche == RegistryHive.Users)
        {
            var i = cle.IndexOf('\\');
            if (i <= 0 || !cle.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)) return false;
            cle = cle[(i + 1)..];
        }
        else if (ruche != RegistryHive.LocalMachine) return false;
        // Un guillemet dans le nom d'une clé, permis par Windows, détournerait la commande de sauvegarde.
        if (cle.Contains('"')) return false;
        foreach (var racine in new[] { "SOFTWARE" + Courante, @"SOFTWARE\WOW6432Node" + Courante })
        {
            if (!cle.StartsWith(racine, StringComparison.OrdinalIgnoreCase)) continue;
            var reste = cle[racine.Length..].Split('\\');
            return valeur is null
                ? reste.Length == 2 && reste[1].Length > 0 && (Egal(reste[0], Desinstallation) || Egal(reste[0], Raccourcis))
                : reste.Length == 1 && Egal(reste[0], Demarrage) && valeur.Length > 0;
        }
        return false;
    }

    private static bool Egal(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}
