using System.IO;
using System.Management;
using System.Net;
using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

[Collection("Historique")]
public sealed class ReseauTests : IDisposable
{
    private readonly ITestOutputHelper _sortie;
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _hosts = ReglagesReseau.FichierHosts;

    public ReseauTests(ITestOutputHelper sortie)
    {
        _sortie = sortie;
        Historique.Dossier = _dossier;
        Historique.ProtegerDossier = false;
        Historique.RetablirListeBlanche();
    }

    public void Dispose()
    {
        ReglagesReseau.FichierHosts = _hosts;
        try { Directory.Delete(_dossier, recursive: true); } catch { }
    }

    // ---------- Connexion ----------

    private static readonly EtatConnexion Bonne = new("Wi-Fi", true, 400, true, true, true, true, true, 12);

    [Fact]
    public void LEndroitDeLaCoupureEstDit()
    {
        static string Titre(EtatConnexion e) => Reseau.Evaluer(e)[0].Titre;
        var coupee = Bonne with { InternetJoignable = false, NomsTraduits = false, PageAttendue = false };
        Assert.Contains("fonctionnelle", Titre(Bonne));
        Assert.Contains("ne sont pas reconnues", Titre(Bonne with { NomsTraduits = false, PageAttendue = false }));
        Assert.Contains("partiel", Titre(Bonne with { PageAttendue = false }));
        Assert.Contains("La box répond", Titre(coupee));
        Assert.Contains("ne répondent pas", Titre(coupee with { BoxRepond = false }));
        Assert.Contains("pas reçu d'adresse", Titre(coupee with { BoxRepond = false, AdresseRecue = false }));
    }

    [Theory]
    [InlineData(false, 100, true)]
    [InlineData(false, 1000, false)]
    [InlineData(true, 72, false)]   // un Wi-Fi lent n'est pas un problème de câble
    [InlineData(false, 0, false)]
    public void UnCableLentEstSignale(bool sansFil, long debit, bool attendu) =>
        Assert.Equal(attendu, Reseau.Evaluer(Bonne with { Sansfil = sansFil, DebitMbits = debit }).Any(r => r.Titre.Contains("câble")));

    [Fact]
    public async Task DiagnosticReel()
    {
        foreach (var r in await Reseau.DiagnostiquerAsync()) _sortie.WriteLine($"[{r.Etiquette}] {r.Titre} | {r.Detail}");
        _sortie.WriteLine("Réception : " + ReglagesReseau.LireReception());
        _sortie.WriteLine("Cartes mises en veille : " + string.Join(", ", ReparationReseau.CartesMisesEnVeille()));
        _sortie.WriteLine("Adresses manuelles : " + string.Join(" | ", ReparationReseau.AdressesManuelles()));
        if (Reseau.CarteUtilisee() is not { } carte) return;
        var mesures = await ServeurDns.MesurerAsync(carte);
        foreach (var m in mesures) _sortie.WriteLine($"DNS {m.Nom} : {m.DelaiTexte}");
        _sortie.WriteLine(ServeurDns.Conseiller(mesures));
    }

    // ---------- Proxy et fichier hosts ----------

    [Fact]
    public void UnProxyDisparuEstUnProbleme()
    {
        Assert.Null(ReglagesReseau.EvaluerProxy(null, " ", _ => false));
        Assert.Equal(Niveau.Probleme, ReglagesReseau.EvaluerProxy("127.0.0.1:8080", null, _ => false)!.Niveau);
        Assert.Equal(Niveau.Attention, ReglagesReseau.EvaluerProxy("127.0.0.1:8080", null, p => p == 8080)!.Niveau);
        Assert.Equal(Niveau.Attention, ReglagesReseau.EvaluerProxy("proxy.exemple.fr:3128", null, _ => false)!.Niveau);
        Assert.Equal(8888, ReglagesReseau.PortLocal("http=localhost:8888;https=proxy.exemple.fr:1"));
    }

    [Theory]
    [InlineData("0.0.0.0 update.microsoft.com www.exemple.fr # note", "update.microsoft.com")]
    [InlineData("# 0.0.0.0 update.microsoft.com", "")]
    [InlineData("127.0.0.1 localhost", "")]
    [InlineData("0.0.0.0 fauxmicrosoft.com", "")]
    [InlineData("::1\twww.google.com\r", "www.google.com")]
    public void SeulsLesSitesSensiblesSontReperes(string ligne, string attendu) =>
        Assert.Equal(attendu, string.Join(",", ReglagesReseau.SitesDetournes(ligne)));

    [Fact]
    public async Task LeFichierHostsEstCorrigePuisRenduALIdentique()
    {
        if (Organisation.GereCePc()) return;
        Directory.CreateDirectory(_dossier);
        var origine = System.Text.Encoding.Latin1.GetBytes("# été\r\n127.0.0.1 localhost\r\n0.0.0.0 update.microsoft.com\r\n192.168.1.5 serveur.maison\r\n");
        ReglagesReseau.FichierHosts = Path.Combine(_dossier, "hosts");
        File.WriteAllBytes(ReglagesReseau.FichierHosts, origine);
        File.SetAttributes(ReglagesReseau.FichierHosts, FileAttributes.ReadOnly);

        await ReglagesReseau.Diagnostiquer().Single(r => r.Titre.Contains("détourné")).Corriger!();
        Assert.DoesNotContain(ReglagesReseau.Diagnostiquer(), r => r.Titre.Contains("détourné"));
        var lignes = File.ReadAllLines(ReglagesReseau.FichierHosts);
        Assert.Contains("192.168.1.5 serveur.maison", lignes);
        Assert.Equal(4, lignes.Length);

        Assert.Empty((await Historique.AnnulerToutAsync()).Erreurs);
        Assert.Equal(origine, File.ReadAllBytes(ReglagesReseau.FichierHosts));
        File.SetAttributes(ReglagesReseau.FichierHosts, FileAttributes.Normal);
    }

    [Theory]
    [InlineData(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxyEnable", true)]
    [InlineData(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxyServer", false)]
    [InlineData(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", true)]
    [InlineData(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "DisabledComponents", false)]
    public void LAnnulationSeLimiteAuxReglagesReseau(RegistryHive ruche, string cle, string nom, bool attendu) =>
        Assert.Equal(attendu, ReglagesReseau.EstOperationConnue(ruche, cle, nom));

    // ---------- DNS ----------

    [Fact]
    public void LaQuestionDnsRespecteLeFormat()
    {
        var q = ServeurDns.Question("a.fr", 0x1234);
        Assert.Equal(new byte[] { 0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1, (byte)'a', 2, (byte)'f', (byte)'r', 0, 0, 1, 0, 1 }, q);
        q[2] = 0x81;
        Assert.True(ServeurDns.EstReponse(q, 0x1234));
        Assert.False(ServeurDns.EstReponse(q, 0x1235));
        q[3] = 2;   // erreur du serveur
        Assert.False(ServeurDns.EstReponse(q, 0x1234));
    }

    [Fact]
    public void LesAdressesDouteusesNAtteignentPasLaLigneDeCommande() =>
        Assert.Equal(new[] { "1.1.1.1", "::1" }, ServeurDns.Adresses("1.1.1.1 &calc,::1"));

    [Fact]
    public void LeConseilDnsResteMesure()
    {
        static MesureDns M(int option, double? delai, bool utilise = false) => new(ServeurDns.Options[option], delai, utilise);
        Assert.Contains("aucun changement", ServeurDns.Conseiller([M(0, 20, true), M(1, 12)]));
        Assert.Contains("Cloudflare répond plus vite", ServeurDns.Conseiller([M(0, 60, true), M(1, 12)]));
        Assert.Contains("ne répond pas", ServeurDns.Conseiller([M(0, null, true), M(2, 30)]));
        Assert.Contains("Aucun service", ServeurDns.Conseiller([M(0, null, true)]));
        Assert.All(ServeurDns.Options.Skip(1).SelectMany(o => o.V4.Concat(o.V6)), a => Assert.True(IPAddress.TryParse(a, out _)));
    }

    // ---------- Essais réels, sur la machine jetable de GitHub ----------

    [FactMachineJetable]
    public async Task DnsReelChangePuisRendu()
    {
        var carte = Reseau.CarteUtilisee()!;
        string Actuels() => string.Join(",", Reseau.CarteUtilisee()!.GetIPProperties().DnsAddresses);
        var avant = Actuels();
        await ServeurDns.ChoisirAsync(carte, ServeurDns.Options[1]);
        _sortie.WriteLine($"DNS {avant} -> {Actuels()}");
        // Windows cite les adresses IPv6 en premier quand la carte en a.
        Assert.Contains("1.1.1.1,1.0.0.1", Actuels());
        Assert.True((await ServeurDns.MesurerAsync(carte)).Single(m => m.Option.Nom == "Cloudflare").Utilise);
        // Annoncé avant une réparation complète, même si l'adresse du PC vient de la box.
        Assert.Contains(ReparationReseau.AdressesManuelles(), r => r.Contains("DNS 1.1.1.1, 1.0.0.1"));
        var fin = await Historique.AnnulerToutAsync();
        Assert.Empty(fin.Erreurs);
        Assert.Empty(fin.Conflits);
        _sortie.WriteLine("Rendu : " + Actuels());
        Assert.Equal(avant, Actuels());
    }

    [FactMachineJetable]
    public async Task ReceptionBrideeEstCorrigeePuisRendue()
    {
        await ReparationReseau.ExigerAsync("netsh.exe", "int tcp set global autotuninglevel=disabled");
        Assert.Equal(0, ReglagesReseau.LireReception());
        await ReglagesReseau.Diagnostiquer().Single(r => r.Titre.Contains("réception")).Corriger!();
        Assert.Equal(3, ReglagesReseau.LireReception());
        Assert.Empty((await Historique.AnnulerToutAsync()).Erreurs);
        Assert.Equal(0, ReglagesReseau.LireReception());
        await ReparationReseau.ExigerAsync("netsh.exe", "int tcp set global autotuninglevel=normal");
    }

    [FactMachineJetable]
    public async Task ProxyEtIpv6CorrigesPuisRendus()
    {
        const string internet = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings", ipv6 = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters";
        var avant = Registry.GetValue(internet, "ProxyEnable", null);
        Registry.SetValue(internet, "ProxyServer", "127.0.0.1:4");
        Registry.SetValue(internet, "ProxyEnable", 1);
        Registry.SetValue(ipv6, "DisabledComponents", 0xFF);
        try
        {
            foreach (var r in ReglagesReseau.Diagnostiquer()) await r.Corriger!();
            Assert.Empty(ReglagesReseau.Diagnostiquer());
            var fin = await Historique.AnnulerToutAsync();
            Assert.Empty(fin.Erreurs);
            Assert.Equal((1, 0xFF), ((int)Registry.GetValue(internet, "ProxyEnable", 0)!, (int)Registry.GetValue(ipv6, "DisabledComponents", 0)!));
        }
        finally
        {
            Registry.SetValue(internet, "ProxyEnable", avant ?? 0);
            using (var k = Registry.LocalMachine.OpenSubKey(ipv6[19..], writable: true)) k!.DeleteValue("DisabledComponents", false);
            using (var k = Registry.CurrentUser.OpenSubKey(internet[18..], writable: true)) k!.DeleteValue("ProxyServer", false);
        }
    }

    [FactMachineJetable]
    public async Task ReparationSimpleEtVeilleReelles()
    {
        await ReparationReseau.SimpleAsync(_sortie.WriteLine);
        Assert.Equal(Niveau.Ok, (await Reseau.DiagnostiquerAsync())[0].Niveau);
        var cartes = ReparationReseau.CartesMisesEnVeille();
        _sortie.WriteLine($"VEILLE : {ReparationReseau.InterdireVeille()} carte(s)");
        Assert.Empty(ReparationReseau.CartesMisesEnVeille());
        Assert.Empty((await Historique.AnnulerToutAsync()).Erreurs);
        Assert.Equal(cartes, ReparationReseau.CartesMisesEnVeille());
    }

    /// <summary>Le résultat n'est visible qu'après un redémarrage, impossible ici : seule l'exécution est vérifiée.</summary>
    [FactMachineJetable]
    public async Task ReparationCompleteReelle() => await ReparationReseau.CompleteAsync(_sortie.WriteLine);
}
