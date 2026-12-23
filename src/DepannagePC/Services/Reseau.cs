using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace DepannagePC.Services;

/// <summary>Ce que les essais de connexion ont donné, du plus proche (la carte) au plus lointain (un site web).</summary>
public sealed record EtatConnexion(string Carte, bool Sansfil, long DebitMbits, bool AdresseRecue, bool BoxRepond, bool InternetJoignable,
    bool NomsTraduits, bool PageAttendue, long? DelaiMs = null);

/// <summary>Vérifie la connexion étape par étape, pour dire où elle est coupée. Lecture seule.</summary>
public static class Reseau
{
    public const string Page = "reseau";
    /// <summary>Page de test de Microsoft, celle que Windows utilise pour savoir s'il est connecté.</summary>
    private const string PageDeTest = "http://www.msftconnecttest.com/connecttest.txt", TexteAttendu = "Microsoft Connect Test";
    private static readonly IPAddress AdresseDeTest = IPAddress.Parse("1.1.1.1");

    public static async Task<List<ResultatDiagnostic>> DiagnostiquerAsync()
    {
        var carte = CarteUtilisee();
        var resultats = new List<ResultatDiagnostic>();
        if (carte is null)
            resultats.Add(new(Niveau.Probleme, "Aucun réseau connecté", "Vérifiez que le Wi-Fi est activé ou que le câble est branché, et que le mode avion est désactivé.", "Voir", Page));
        else resultats.AddRange(Evaluer(await EssayerAsync(carte)));
        resultats.AddRange(ReglagesReseau.Diagnostiquer());
        return resultats;
    }

    // ---------- Carte réseau ----------

    /// <summary>La carte qui mène à Internet, ou à défaut une carte branchée. Null si rien n'est connecté.</summary>
    public static NetworkInterface? CarteUtilisee()
    {
        var actives = NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)).ToList();
        if (GetBestInterface(BitConverter.ToUInt32(AdresseDeTest.GetAddressBytes()), out var index) == 0
            && actives.FirstOrDefault(i => Index(i) == index) is { } meilleure) return meilleure;
        return actives.FirstOrDefault(i => i.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet);
    }

    /// <summary>Numéro donné par Windows à la carte ; null quand IPv4 y est désactivé.</summary>
    public static int? Index(NetworkInterface carte)
    {
        try { return carte.GetIPProperties().GetIPv4Properties()?.Index; }
        catch (NetworkInformationException) { return null; }
    }

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint adresse, out int index);

    // ---------- Essais ----------

    private static async Task<EtatConnexion> EssayerAsync(NetworkInterface carte)
    {
        var ip = carte.GetIPProperties();
        // 169.254 : adresse que Windows s'attribue lui-même quand la box n'a pas répondu.
        var recue = ip.UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.Address.GetAddressBytes() is not [169, 254, _, _])
                    || ip.UnicastAddresses.Any(a => a.Address is { AddressFamily: AddressFamily.InterNetworkV6, IsIPv6LinkLocal: false });
        var passerelle = ip.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => !a.Equals(IPAddress.Any));
        var box = passerelle is null ? Task.FromResult(false) : RepondAsync(passerelle);
        var internet = MesurerConnexionAsync(AdresseDeTest);
        var page = PageDeTestAsync();
        var noms = TraduireAsync("www.microsoft.com");
        await Task.WhenAll(box, internet, page, noms);
        var (joint, correcte) = page.Result;
        return new(carte.Name, carte.NetworkInterfaceType == NetworkInterfaceType.Wireless80211, carte.Speed / 1_000_000, recue, box.Result,
            internet.Result is not null || joint, noms.Result, correcte, internet.Result);
    }

    private static async Task<bool> RepondAsync(IPAddress adresse)
    {
        try
        {
            using var ping = new Ping();
            return (await ping.SendPingAsync(adresse, 2000)).Status == IPStatus.Success;
        }
        catch (PingException) { return false; }
    }

    /// <summary>Durée d'ouverture d'une connexion, en millisecondes ; null si l'adresse ne répond pas. Un ping serait souvent filtré.</summary>
    private static async Task<long?> MesurerConnexionAsync(IPAddress adresse)
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var client = new TcpClient(adresse.AddressFamily);
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            await client.ConnectAsync(adresse, 443, limite.Token);
            return chrono.ElapsedMilliseconds;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException) { return null; }
    }

    private static async Task<bool> TraduireAsync(string nom)
    {
        try { return (await Dns.GetHostAddressesAsync(nom).WaitAsync(TimeSpan.FromSeconds(8))).Length > 0; }
        catch (Exception ex) when (ex is SocketException or TimeoutException) { return false; }
    }

    private static async Task<(bool Joint, bool Correcte)> PageDeTestAsync()
    {
        try
        {
            // Sans proxy : son réglage est vérifié à part.
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(8) };
            using var reponse = await client.GetAsync(PageDeTest);
            return (true, (await reponse.Content.ReadAsStringAsync()).Trim() == TexteAttendu);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { return (false, false); }
    }

    // ---------- Verdict ----------

    internal static List<ResultatDiagnostic> Evaluer(EtatConnexion e)
    {
        var resultats = new List<ResultatDiagnostic> { EvaluerConnexion(e) };
        if (!e.Sansfil && e.DebitMbits is > 0 and <= 100)
            resultats.Add(new(Niveau.Attention, $"Connexion par câble limitée à {e.DebitMbits} Mbit/s",
                "La plupart des PC et des box atteignent 1 000 Mbit/s. Un câble ancien ou abîmé est la cause la plus fréquente : essayez un câble de catégorie 5e ou supérieure.", "Voir", Page));
        return resultats;
    }

    private static ResultatDiagnostic EvaluerConnexion(EtatConnexion e)
    {
        ResultatDiagnostic Coupure(string titre, string detail) => new(Niveau.Probleme, titre, detail, "Voir", Page);
        if (e.PageAttendue)
            return new(Niveau.Ok, "Connexion à Internet fonctionnelle", $"{e.Carte}{(e.DelaiMs is { } ms ? $", délai de réponse de {ms} ms" : "")}.", "Voir", Page);
        if (e.InternetJoignable && !e.NomsTraduits)
            return Coupure("Les adresses des sites ne sont pas reconnues", "Internet répond, mais le service qui traduit les noms de sites (DNS) ne fonctionne pas. Lancez la réparation simple, puis choisissez un autre DNS si nécessaire.");
        if (e.InternetJoignable)
            return new(Niveau.Attention, "Accès à Internet partiel", "Une page de connexion (hôtel, école, réseau d'entreprise) attend peut-être une validation : ouvrez le navigateur. Un filtrage du réseau peut aussi en être la cause.", "Voir", Page);
        if (!e.AdresseRecue)
            return Coupure("Le PC n'a pas reçu d'adresse sur le réseau", $"{e.Carte} est connecté, mais la box ne lui a pas attribué d'adresse. Lancez la réparation simple, puis redémarrez la box si le problème persiste.");
        return e.BoxRepond
            ? Coupure("La box répond, mais pas Internet", "Le PC communique avec la box : la coupure se situe après elle. Redémarrez la box, puis contactez le fournisseur d'accès si le problème persiste.")
            : Coupure("Internet et la box ne répondent pas", "Rapprochez-vous de la box ou vérifiez le câble. Lancez ensuite la réparation simple et redémarrez la box.");
    }
}
