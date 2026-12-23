using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>Un service DNS proposé. Sans adresse : celui de la box, donné automatiquement.</summary>
public sealed record OptionDns(string Nom, string Description, string[] V4, string[] V6)
{
    public bool Automatique => V4.Length == 0;
}

/// <summary>Résultat d'une mesure, tel qu'affiché. <paramref name="DelaiMs"/> est null si le service ne répond pas.</summary>
public sealed record MesureDns(OptionDns Option, double? DelaiMs, bool Utilise)
{
    public string Nom => Option.Nom + (Utilise ? " (utilisé actuellement)" : "");
    public string DelaiTexte => DelaiMs is { } d ? $"{d:0} ms" : "Pas de réponse";
    public bool Disponible => DelaiMs is not null;
}

/// <summary>
/// Le DNS traduit les noms de sites en adresses. Cette classe mesure les services connus depuis ce PC,
/// puis change celui de la carte utilisée. L'ancien réglage est noté dans l'Historique.
/// </summary>
public static class ServeurDns
{
    private const string CleV4 = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\", CleV6 = @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\";

    public static readonly IReadOnlyList<OptionDns> Options = new OptionDns[]
    {
        new("Automatique", "Celui de la box ou du fournisseur d'accès. Choix d'origine de Windows, nécessaire pour certains décodeurs TV et réseaux d'entreprise.", [], []),
        new("Cloudflare", "Service gratuit, souvent le plus rapide. Ne bloque aucun site.", ["1.1.1.1", "1.0.0.1"], ["2606:4700:4700::1111", "2606:4700:4700::1001"]),
        new("Quad9", "Service gratuit d'une fondation suisse. Bloque les sites malveillants connus.", ["9.9.9.9", "149.112.112.112"], ["2620:fe::fe", "2620:fe::9"]),
        new("Google", "Service gratuit et très répandu. Ne bloque aucun site.", ["8.8.8.8", "8.8.4.4"], ["2001:4860:4860::8888", "2001:4860:4860::8844"]),
    };

    // ---------- Réglage actuel ----------

    /// <summary>Adresses saisies à la main sur cette carte, séparées par des virgules ; vide en mode automatique.</summary>
    private static string LireManuel(string cle, string carte) => LireListe(cle, carte, "NameServer");

    /// <summary>DNS IPv4 et IPv6 saisis à la main sur une carte ; vide en mode automatique.</summary>
    public static string Manuels(string carte) =>
        string.Join(", ", Adresses(LireManuel(CleV4, carte)).Concat(Adresses(LireManuel(CleV6, carte))));

    private static string LireListe(string cle, string carte, string nom)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey(cle + carte);
        return string.Join(",", Adresses(k?.GetValue(nom) as string));
    }

    /// <summary>Windows sépare les adresses par des virgules ou par des espaces selon l'outil qui les a écrites.</summary>
    internal static string[] Adresses(string? liste) => (liste ?? "").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)
        .Where(a => IPAddress.TryParse(a, out _)).ToArray();

    // ---------- Mesure ----------

    public static async Task<List<MesureDns>> MesurerAsync(NetworkInterface carte)
    {
        var manuel = LireManuel(CleV4, carte.Id);
        var mesures = new List<MesureDns>();
        // L'une après l'autre : lancées ensemble, elles se gêneraient sur une connexion lente.
        foreach (var o in Options)
        {
            var serveur = o.Automatique ? Adresses(LireListe(CleV4, carte.Id, "DhcpNameServer")).FirstOrDefault() ?? DnsDeWindows(carte, manuel) : o.V4[0];
            var utilise = o.Automatique ? manuel.Length == 0 : Adresses(manuel).FirstOrDefault() == o.V4[0];
            mesures.Add(new(o, serveur is null ? null : await DelaiAsync(IPAddress.Parse(serveur)), utilise));
        }
        return mesures;
    }

    /// <summary>Box qui ne donne son DNS qu'en IPv6 : l'adresse vient alors de Windows.</summary>
    private static string? DnsDeWindows(NetworkInterface carte, string manuel) => manuel.Length > 0 ? null
        : carte.GetIPProperties().DnsAddresses.FirstOrDefault(a => !a.IsIPv6SiteLocal)?.ToString();

    private static readonly string[] SitesDeMesure = { "www.wikipedia.org", "www.microsoft.com", "www.service-public.fr", "www.youtube.com", "www.lemonde.fr" };

    /// <summary>Délai médian, en millisecondes. La première question ne compte pas : elle réveille la connexion.</summary>
    private static async Task<double?> DelaiAsync(IPAddress serveur)
    {
        var delais = new List<double>();
        if (await InterrogerAsync(serveur, SitesDeMesure[0]) is null && await InterrogerAsync(serveur, SitesDeMesure[1]) is null) return null;
        foreach (var site in SitesDeMesure)
            if (await InterrogerAsync(serveur, site) is { } ms) delais.Add(ms);
        return delais.Count < 3 ? null : delais.Order().ElementAt(delais.Count / 2);
    }

    /// <summary>Pose une question directement au serveur, sans passer par la mémoire de Windows.</summary>
    private static async Task<double?> InterrogerAsync(IPAddress serveur, string site)
    {
        try
        {
            using var client = new UdpClient(serveur.AddressFamily);
            client.Connect(serveur, 53);
            var numero = (ushort)Random.Shared.Next(1, ushort.MaxValue);
            using var limite = new CancellationTokenSource(1500);
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            await client.SendAsync(Question(site, numero), limite.Token);
            var reponse = (await client.ReceiveAsync(limite.Token)).Buffer;
            return EstReponse(reponse, numero) ? chrono.Elapsed.TotalMilliseconds : null;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException) { return null; }
    }

    /// <summary>Question DNS au format du RFC 1035 : en-tête de 12 octets, nom découpé, type A, classe Internet.</summary>
    internal static byte[] Question(string site, ushort numero)
    {
        var octets = new List<byte> { (byte)(numero >> 8), (byte)numero, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var morceau in site.Split('.'))
        {
            octets.Add((byte)morceau.Length);
            octets.AddRange(System.Text.Encoding.ASCII.GetBytes(morceau));
        }
        octets.AddRange([0, 0, 1, 0, 1]);
        return octets.ToArray();
    }

    /// <summary>Même numéro, bit « réponse » présent et code d'erreur nul.</summary>
    internal static bool EstReponse(byte[] r, ushort numero) =>
        r.Length > 12 && r[0] == (byte)(numero >> 8) && r[1] == (byte)numero && (r[2] & 0x80) != 0 && (r[3] & 0x0F) == 0;

    /// <summary>Conseil honnête : changer de DNS n'augmente pas le débit, et un petit écart ne se remarque pas.</summary>
    internal static string Conseiller(IReadOnlyList<MesureDns> mesures)
    {
        var actuel = mesures.FirstOrDefault(m => m.Utilise);
        if (mesures.Where(m => m.Disponible).MinBy(m => m.DelaiMs) is not { } meilleur) return "Aucun service DNS ne répond : vérifiez d'abord la connexion.";
        if (actuel is null) return $"Un DNS choisi manuellement est utilisé. Le plus rapide des services testés est {meilleur.Option.Nom} ({meilleur.DelaiTexte}).";
        if (!actuel.Disponible) return $"Le DNS actuel ne répond pas. Choix conseillé : {meilleur.Option.Nom} ({meilleur.DelaiTexte}).";
        return actuel.DelaiMs - meilleur.DelaiMs > 15
            ? $"{meilleur.Option.Nom} répond plus vite ({meilleur.DelaiTexte} au lieu de {actuel.DelaiTexte}). Les pages commenceront à s'ouvrir un peu plus tôt ; le débit ne change pas."
            : "Le DNS actuel est déjà assez rapide : aucun changement nécessaire.";
    }

    // ---------- Changement ----------

    /// <summary>Applique un service à la carte. Si les sites ne sont plus reconnus ensuite, l'ancien réglage revient aussitôt.</summary>
    public static async Task ChoisirAsync(NetworkInterface carte, OptionDns option)
    {
        if (Organisation.GereCePc()) throw new InvalidOperationException(Organisation.Refus);
        Historique.VerifierDisponible();
        var (ancienV4, ancienV6) = (LireManuel(CleV4, carte.Id), LireManuel(CleV6, carte.Id));
        // Sans IPv6 sur cette carte, son réglage n'est pas touché.
        var v6 = carte.Supports(NetworkInterfaceComponent.IPv6);
        var (nouveauV4, nouveauV6) = (string.Join(",", option.V4), v6 ? string.Join(",", option.V6) : ancienV6);
        if ((ancienV4, ancienV6) == (nouveauV4, nouveauV6)) return;
        try
        {
            await AppliquerAsync(carte, nouveauV4, nouveauV6 == ancienV6 ? null : nouveauV6);
            if (!option.Automatique && await InterrogerAsync(IPAddress.Parse(option.V4[0]), SitesDeMesure[0]) is null
                                    && await InterrogerAsync(IPAddress.Parse(option.V4[1]), SitesDeMesure[1]) is null)
                throw new InvalidOperationException($"{option.Nom} ne répond pas depuis ce réseau.");
        }
        catch (InvalidOperationException ex)
        {
            await AppliquerAsync(carte, ancienV4, nouveauV6 == ancienV6 ? null : ancienV6);
            throw new InvalidOperationException(ex.Message + " Le réglage précédent a été rétabli.", ex);
        }
        Historique.Ajouter(new Changement
        {
            Module = "Réseau", Description = $"DNS de « {carte.Name} » : {option.Nom}", Type = Historique.TypeDns,
            Donnees =
            {
                ["carte"] = carte.Id, ["ancienV4"] = ancienV4, ["nouveauV4"] = nouveauV4,
                ["ancienV6"] = nouveauV6 == ancienV6 ? null : ancienV6,   // null : IPv6 n'a pas été modifié
            },
        });
    }

    public static async Task AnnulerAsync(Changement c, bool forcer)
    {
        var id = c.Donnees.GetValueOrDefault("carte");
        var carte = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(i => i.Id == id)
                    ?? throw new InvalidOperationException("Cette carte réseau est débranchée ou désactivée. Reconnectez-la, puis réessayez.");
        if (!forcer && LireManuel(CleV4, carte.Id) != c.Donnees.GetValueOrDefault("nouveauV4"))
            throw new ConflitAnnulationException($"« {c.Description} » : le DNS a été changé depuis.");
        await AppliquerAsync(carte, c.Donnees.GetValueOrDefault("ancienV4") ?? "", c.Donnees.GetValueOrDefault("ancienV6"));
    }

    /// <param name="v6">Null : ne pas toucher à IPv6. Vide : automatique.</param>
    private static async Task AppliquerAsync(NetworkInterface carte, string v4, string? v6)
    {
        var index = Reseau.Index(carte) ?? throw new InvalidOperationException("IPv4 est désactivé sur cette carte.");
        await ReglerAsync("ipv4", index, v4);
        if (v6 is not null) await ReglerAsync("ipv6", index, v6);
        await ReparationReseau.ViderDnsAsync();
    }

    /// <summary>Seules de vraies adresses, relues par <see cref="Adresses"/>, atteignent la ligne de commande.</summary>
    private static async Task ReglerAsync(string famille, int index, string liste)
    {
        var adresses = Adresses(liste);
        if (adresses.Length == 0)
        {
            await ReparationReseau.ExigerAsync("netsh.exe", $"interface {famille} set dnsservers name={index} source=dhcp validate=no");
            return;
        }
        await ReparationReseau.ExigerAsync("netsh.exe", $"interface {famille} set dnsservers name={index} source=static address={adresses[0]} validate=no");
        for (var i = 1; i < adresses.Length; i++)
            await ReparationReseau.ExigerAsync("netsh.exe", $"interface {famille} add dnsservers name={index} address={adresses[i]} index={i + 1} validate=no");
    }
}
