using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>
/// Réglages réseau laissés par un logiciel indésirable ou un « optimiseur » : proxy, sites détournés,
/// réception bridée, IPv6 coupé. Chaque correction remet la valeur normale de Windows et s'annule.
/// </summary>
public static class ReglagesReseau
{
    private const string Module = "Réseau";
    private const string CleInternet = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const string CleIpv6 = @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", NomIpv6 = "DisabledComponents";
    private const string ProxyActif = "ProxyEnable", ScriptProxy = "AutoConfigURL";

    internal static List<ResultatDiagnostic> Diagnostiquer()
    {
        // Sur un PC d'entreprise, proxy et sites redirigés sont le plus souvent voulus.
        if (Organisation.GereCePc()) return new();
        return new[] { Proxy(), Hosts(), Reception(), Ipv6() }.OfType<ResultatDiagnostic>().ToList();
    }

    /// <summary>Liste blanche pour l'annulation. La ruche CurrentUser désigne ici le compte de la session (voir <see cref="Historique"/>).</summary>
    public static bool EstOperationConnue(RegistryHive ruche, string cle, string nom)
    {
        bool Est(string c, string n) => cle.Equals(c, StringComparison.OrdinalIgnoreCase) && nom.Equals(n, StringComparison.OrdinalIgnoreCase);
        return ruche == RegistryHive.CurrentUser ? Est(CleInternet, ProxyActif) || Est(CleInternet, ScriptProxy)
            : ruche == RegistryHive.LocalMachine && Est(CleIpv6, NomIpv6);
    }

    // ---------- Proxy ----------

    private static ResultatDiagnostic? Proxy()
    {
        using var hku = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
        using var k = hku.OpenSubKey(Utilisateur.Sid + "\\" + CleInternet);
        var serveur = k?.GetValue(ProxyActif) is 1 ? k.GetValue("ProxyServer") as string : null;
        var ports = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(p => p.Port).ToHashSet();
        return EvaluerProxy(serveur, k?.GetValue(ScriptProxy) as string, ports.Contains);
    }

    internal static ResultatDiagnostic? EvaluerProxy(string? serveur, string? script, Func<int, bool> portOuvert)
    {
        if (string.IsNullOrWhiteSpace(serveur) && string.IsNullOrWhiteSpace(script)) return null;
        // Proxy installé sur ce PC par un logiciel disparu depuis : plus aucun site ne s'ouvre.
        var mort = PortLocal(serveur) is { } port && !portOuvert(port);
        var quoi = string.IsNullOrWhiteSpace(serveur) ? script : serveur;
        return new(mort ? Niveau.Probleme : Niveau.Attention, mort ? "Navigation bloquée par un proxy inactif" : "La navigation passe par un proxy",
            $"Les sites sont ouverts par un intermédiaire : {quoi}. " + (mort
                ? "Le logiciel correspondant ne fonctionne plus, ce qui empêche l'ouverture des sites."
                : "Si vous ne l'avez pas installé (filtrage, contrôle parental, entreprise), il s'agit souvent d'un logiciel indésirable."), "Retirer")
        {
            Confirmation = "Désactiver le proxy ?\n\nConséquence : le navigateur se connecte directement aux sites. À éviter si une école, une entreprise ou un filtrage parental l'a mis en place.",
            Corriger = () =>
            {
                var groupe = "proxy:" + Guid.NewGuid().ToString("N")[..8];
                if (!string.IsNullOrWhiteSpace(serveur))
                    Historique.ModifierValeurRegistre(Module, "Proxy désactivé", RegistryHive.CurrentUser, CleInternet, ProxyActif, 0, RegistryValueKind.DWord, groupe);
                if (!string.IsNullOrWhiteSpace(script))
                    Historique.SupprimerValeurRegistre(Module, "Script de proxy retiré", RegistryHive.CurrentUser, CleInternet, ScriptProxy, groupe);
                PrevenirNavigateurs();
                return Task.FromResult("Le proxy est désactivé. Fermez puis rouvrez le navigateur.");
            }
        };
    }

    /// <summary>Port d'un proxy situé sur ce PC (« 127.0.0.1:8080 », « http=localhost:8080;https=… »), sinon null.</summary>
    internal static int? PortLocal(string? serveur)
    {
        foreach (var morceau in (serveur ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var adresse = morceau[(morceau.IndexOf('=') + 1)..];
            if (Uri.TryCreate(adresse.Contains("://") ? adresse : "http://" + adresse, UriKind.Absolute, out var u) && u.IsLoopback) return u.Port;
        }
        return null;
    }

    /// <summary>Les navigateurs gardent le réglage en mémoire : Windows les prévient du changement.</summary>
    private static void PrevenirNavigateurs()
    {
        InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0);   // réglages modifiés
        InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0);   // relire
    }

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOption(IntPtr session, int option, IntPtr valeur, int taille);

    // ---------- Fichier hosts ----------

    /// <summary>Modifiable par les tests uniquement.</summary>
    internal static string FichierHosts { get; set; } = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts");
    private const string Marque = "# Retiré par DépannagePC : ";

    /// <summary>Un site de cette liste détourné sur le PC empêche les mises à jour, la protection ou la connexion à un compte.</summary>
    private static readonly string[] SitesSensibles =
    {
        "microsoft.com", "windows.com", "windowsupdate.com", "live.com", "office.com", "msftconnecttest.com", "google.com", "google.fr", "youtube.com",
        "facebook.com", "paypal.com", "avast.com", "avg.com", "avira.com", "bitdefender.com", "eset.com", "kaspersky.com", "malwarebytes.com", "mcafee.com", "norton.com",
    };

    private static ResultatDiagnostic? Hosts()
    {
        if (!File.Exists(FichierHosts)) return null;
        var detournes = File.ReadLines(FichierHosts).SelectMany(SitesDetournes).Distinct().ToList();
        if (detournes.Count == 0) return null;
        return new(Niveau.Attention, detournes.Count == 1 ? "Un site important est détourné" : $"{detournes.Count} sites importants sont détournés",
            $"Le fichier « hosts » de Windows bloque ou redirige : {string.Join(", ", detournes.Take(4))}{(detournes.Count > 4 ? "…" : "")}. Les mises à jour ou la protection peuvent en être affectées.", "Rétablir")
        {
            Confirmation = "Rétablir l'accès normal à ces sites ?\n\n" + string.Join("\n", detournes.Take(12)) + (detournes.Count > 12 ? "\n…" : "") +
                           "\n\nConséquence : seules ces lignes sont neutralisées. Le reste du fichier est conservé.",
            Corriger = CorrigerHostsAsync,
        };
    }

    /// <summary>Sites sensibles cités par une ligne active du fichier. Une ligne se lit « adresse site site # remarque ».</summary>
    internal static IEnumerable<string> SitesDetournes(string ligne)
    {
        var morceaux = ligne.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (morceaux.Length < 2 || !IPAddress.TryParse(morceaux[0], out _)) return Array.Empty<string>();
        return morceaux.Skip(1).Select(m => m.ToLowerInvariant()).Where(m => SitesSensibles.Any(s => m == s || m.EndsWith("." + s)));
    }

    private static async Task<string> CorrigerHostsAsync()
    {
        Historique.VerifierDisponible();
        var origine = await File.ReadAllBytesAsync(FichierHosts);
        Directory.CreateDirectory(Historique.DossierSauvegardes);
        var sauvegarde = Path.Combine(Historique.DossierSauvegardes, $"{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.hosts");
        await File.WriteAllBytesAsync(sauvegarde, origine);
        // Latin1 garde chaque octet tel quel, quel que soit l'encodage choisi par celui qui a écrit le fichier.
        var lignes = Encoding.Latin1.GetString(origine).Split('\n').Select(l => SitesDetournes(l).Any() ? Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(Marque)) + l : l);
        var nouveau = Encoding.Latin1.GetBytes(string.Join('\n', lignes));
        await EcrireHostsAsync(nouveau);
        Historique.Ajouter(new Changement
        {
            Module = Module, Description = "Accès rétabli aux sites détournés (fichier hosts)", Type = Historique.TypeFichierHosts,
            Donnees = { ["sauvegarde"] = sauvegarde, ["empreinte"] = Empreinte(nouveau) },
        });
        await ReparationReseau.ViderDnsAsync();
        return "L'accès normal à ces sites est rétabli.";
    }

    public static async Task AnnulerHostsAsync(Changement c, bool forcer)
    {
        var sauvegarde = Historique.SauvegardeFiable(c, ".hosts");
        if (!forcer && File.Exists(FichierHosts) && Empreinte(await File.ReadAllBytesAsync(FichierHosts)) != c.Donnees.GetValueOrDefault("empreinte"))
            throw new ConflitAnnulationException($"« {c.Description} » : le fichier a été modifié depuis.");
        await EcrireHostsAsync(await File.ReadAllBytesAsync(sauvegarde));
        await ReparationReseau.ViderDnsAsync();
    }

    private static string Empreinte(byte[] contenu) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(contenu));

    /// <summary>Le fichier est souvent en lecture seule, justement pour empêcher sa remise en état.</summary>
    private static async Task EcrireHostsAsync(byte[] contenu)
    {
        var attributs = File.Exists(FichierHosts) ? File.GetAttributes(FichierHosts) : FileAttributes.Normal;
        if (attributs.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(FichierHosts, attributs & ~FileAttributes.ReadOnly);
        try { await File.WriteAllBytesAsync(FichierHosts, contenu); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Le fichier hosts est protégé, sans doute par l'antivirus. Autorisez DépannagePC dans l'antivirus, puis réessayez.", ex);
        }
        finally { if (attributs.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(FichierHosts, attributs); }
    }

    // ---------- Réception (« autotuning ») ----------

    /// <summary>Noms attendus par netsh, dans l'ordre des valeurs de Windows (0 à 4). « normal » est la valeur d'origine.</summary>
    private static readonly string[] NiveauxReception = { "disabled", "highlyrestricted", "restricted", "normal", "experimental" };
    private const int ReceptionNormale = 3;

    internal static int? LireReception()
    {
        using var recherche = new ManagementObjectSearcher(@"root\StandardCimv2", "SELECT AutoTuningLevelLocal FROM MSFT_NetTCPSetting WHERE SettingName='Internet'");
        using var trouves = recherche.Get();
        foreach (var reglage in trouves.Cast<ManagementObject>())
            using (reglage)
                if (reglage["AutoTuningLevelLocal"] is { } v) return Convert.ToInt32(v);
        return null;
    }

    private static ResultatDiagnostic? Reception() => LireReception() is not { } niveau || niveau is < 0 or >= ReceptionNormale ? null
        : new(Niveau.Attention, "Débit de réception limité",
            "Un « optimiseur » a restreint la quantité de données que Windows accepte à la fois. Les téléchargements sont plus lents, surtout avec la fibre.", "Corriger")
        {
            Confirmation = "Rétablir le réglage normal de Windows ?\n\nConséquence : Windows adapte de nouveau la réception au débit de la connexion. Effet immédiat.",
            Corriger = async () =>
            {
                Historique.VerifierDisponible();
                await ReglerReceptionAsync(ReceptionNormale);
                Historique.Ajouter(new Changement
                {
                    Module = Module, Description = "Débit de réception rétabli", Type = Historique.TypeReceptionReseau,
                    Donnees = { ["ancien"] = niveau.ToString() },
                });
                return "Le réglage normal de Windows est rétabli.";
            }
        };

    private static Task ReglerReceptionAsync(int niveau) => ReparationReseau.ExigerAsync("netsh.exe", $"int tcp set global autotuninglevel={NiveauxReception[niveau]}");

    public static async Task AnnulerReceptionAsync(Changement c, bool forcer)
    {
        if (!int.TryParse(c.Donnees.GetValueOrDefault("ancien"), out var ancien) || ancien is < 0 or >= ReceptionNormale)
            throw new InvalidOperationException("Réglage de réception inconnu : annulation refusée par sécurité.");
        if (!forcer && LireReception() != ReceptionNormale) throw new ConflitAnnulationException($"« {c.Description} » : le réglage a été changé depuis.");
        await ReglerReceptionAsync(ancien);
    }

    // ---------- IPv6 ----------

    private static ResultatDiagnostic? Ipv6()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey(CleIpv6);
        // 0xFF coupe tout IPv6. Les autres valeurs (préférence à IPv4, tunnels) sont des choix admis par Microsoft.
        if (k?.GetValue(NomIpv6) is not int valeur || (valeur & 0xFF) != 0xFF) return null;
        return new(Niveau.Attention, "IPv6 désactivé dans tout Windows",
            "Microsoft déconseille ce réglage, souvent présenté comme une optimisation : certaines fonctions de Windows en dépendent.", "Corriger")
        {
            Confirmation = "Réactiver IPv6 ?\n\nConséquence : Windows utilise de nouveau les deux types d'adresses. Effectif après un redémarrage.",
            Corriger = () =>
            {
                Historique.SupprimerValeurRegistre(Module, "IPv6 réactivé", RegistryHive.LocalMachine, CleIpv6, NomIpv6);
                return Task.FromResult("IPv6 est réactivé. Redémarrez le PC pour terminer.");
            }
        };
    }
}
