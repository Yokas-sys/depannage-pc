using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using DepannagePC.Pages;
using DepannagePC.Services;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

/// <summary>Sécurité de la régulation, vérifiée sur un faux matériel : aucun ventilateur réel n'est commandé.</summary>
public class RegulateurTests
{
    private sealed class FauxMateriel : IMaterielVentilateurs
    {
        public float? Processeur = 45, Graphique;
        public float? Tours = 900;
        public string Prise = "CPU Fan";
        /// <summary>Dernière commande : une puissance, ou null si le BIOS a la main.</summary>
        public float? Commande;
        public int Envois, Retours;
        public LectureVentilateurs LireVentilateurs() => new(Processeur, Graphique, new[] { new EtatVentilateur("v", Prise, Tours, Commande) });
        public void Regler(string id, float puissance) { Commande = puissance; Envois++; }
        public void Rendre(string id) { Commande = null; Retours++; }
    }

    private static readonly ReglageVentilateur[] Equilibre = { new() { Id = "v", Profil = ProfilVentilateur.Equilibre } };

    private static void Tourner(Regulateur r, int fois, ReglageVentilateur[]? reglages = null)
    {
        for (var i = 0; i < fois; i++) r.Tourner(reglages ?? Equilibre);
    }

    [Theory]
    [InlineData(20, 35)]
    [InlineData(45, 40)]
    [InlineData(60, 60)]
    [InlineData(85, 100)]
    [InlineData(95, 100)]
    public void LaCourbeSuitLaTemperature(float temperature, float puissance) => Assert.Equal(puissance, Equilibre[0].Puissance(temperature));

    [Fact]
    public void UneCourbeAbimeeResteSure()
    {
        Assert.Equal(new[] { 30, 60, 60, 100, 100 }, ReglageVentilateur.Normaliser([0, 60, 10, 500, 20]));
        Assert.Equal(ReglageVentilateur.Courbe(ProfilVentilateur.Equilibre), ReglageVentilateur.Normaliser([1, 2]));
        Assert.Equal(100, new ReglageVentilateur { Puissances = [30, 30, 30, 30, 30] }.Puissance(90));
    }

    [Fact]
    public void LaVitesseMonteViteEtNOscillePas()
    {
        var m = new FauxMateriel { Processeur = 80 };
        var r = new Regulateur(m);
        Tourner(r, 1);
        Assert.Equal(100, m.Commande);
        m.Processeur = 60;
        Tourner(r, 1);
        Assert.Equal(98, m.Commande);   // descente progressive
        void Hesiter() { for (var i = 0; i < 60; i++) { m.Processeur = 60 - i % 3; Tourner(r, 1); } }
        Hesiter();
        var (stable, envois) = (m.Commande, m.Envois);
        Hesiter();
        Assert.Equal((stable, envois), (m.Commande, m.Envois));
    }

    [Fact]
    public void ChaleurCritiqueDonneLaPleineVitesse()
    {
        var m = new FauxMateriel { Processeur = 50 };
        var r = new Regulateur(m);
        Tourner(r, 1);
        m.Processeur = 91;
        Tourner(r, 1);
        Assert.Equal(100, m.Commande);
        Assert.Contains("91 °C", r.Alerte);
        m.Processeur = 85;   // pas de retour avant 80 °C
        Tourner(r, 1);
        Assert.NotNull(r.Alerte);
        m.Processeur = 70;
        Tourner(r, 1);
        Assert.Null(r.Alerte);
    }

    [Fact]
    public void TemperatureIllisibleRendLaMainAuBios()
    {
        var m = new FauxMateriel();
        var r = new Regulateur(m);
        Tourner(r, 1);
        m.Processeur = null;
        Tourner(r, 2);
        Assert.NotNull(m.Commande);     // une lecture manquée ne change rien
        Tourner(r, 1);
        Assert.Null(m.Commande);
        Assert.NotNull(r.Alerte);
        m.Processeur = 45;
        Tourner(r, 1);
        Assert.NotNull(m.Commande);
        Assert.Null(r.Alerte);
    }

    [Fact]
    public void ApresUnArretBrutalUneTemperatureIllisibleDonneLaPleineVitesse()
    {
        var m = new FauxMateriel { Processeur = null, Commande = 30 };   // vitesse laissée par le service tué
        var r = new Regulateur(m, origineConnue: false);
        Tourner(r, 3);
        Assert.Equal((100f, 0), (m.Commande, m.Retours));
        Assert.Contains("pleine vitesse", r.Alerte);
        m = new FauxMateriel { Processeur = null, Commande = null };
        Tourner(new Regulateur(m, origineConnue: false), 3, []);         // laissé au BIOS : jamais commandé
        Assert.Equal(0, m.Envois);
    }

    [Fact]
    public void VentilateurArreteEstRelancePuisRenduAuBios()
    {
        var m = new FauxMateriel();
        var r = new Regulateur(m);
        Tourner(r, 1);
        var tropBas = m.Commande;
        m.Tours = 0;
        Tourner(r, 3);
        Assert.Equal(100, m.Commande);
        m.Tours = 1200;
        Tourner(r, 80);
        Assert.Equal(tropBas + 15, m.Commande);   // ne redescend plus à la vitesse où il s'est arrêté
        m.Tours = 0;
        Tourner(r, 10);
        Assert.Null(m.Commande);
        Assert.Contains("ne tourne plus", r.Alerte);
    }

    [Fact]
    public void LeVentilateurDuBoitierSuitLaCarteGraphique()
    {
        var m = new FauxMateriel { Prise = "System Fan #2", Processeur = 40, Graphique = 80 };
        Tourner(new Regulateur(m), 1);
        Assert.Equal(100, m.Commande);
        m = new FauxMateriel { Processeur = 40, Graphique = 80 };
        Tourner(new Regulateur(m), 1);
        Assert.Equal(35, m.Commande);
    }

    [Fact]
    public void SansReglageRienNEstCommande()
    {
        var m = new FauxMateriel();
        var r = new Regulateur(m);
        Tourner(r, 3, []);
        Assert.Equal((0, 0), (m.Envois, m.Retours));
        Tourner(r, 1);
        Tourner(r, 1, [new() { Id = "v", Profil = ProfilVentilateur.Bios }]);
        Assert.Equal(1, m.Retours);
        Assert.True(r.RendreTout());
    }

    [Fact]
    public void ApresUnArretBrutalLaPleineVitesseRemplaceLeRetourAuBios()
    {
        var m = new FauxMateriel();
        var r = new Regulateur(m, origineConnue: false);
        Tourner(r, 1);
        Assert.False(r.RendreTout());
        Assert.Equal((100, 0), (m.Commande, m.Retours));
    }

    [Theory]
    [InlineData("CPU Fan", "Ventilateur du processeur")]
    [InlineData("CPU Optional Fan", "Ventilateur du processeur (seconde prise)")]
    [InlineData("System Fan #2", "Ventilateur du boîtier n° 2")]
    [InlineData("Fan #3", "Ventilateur n° 3")]
    [InlineData("PCH Fan", "Ventilateur de la carte mère")]
    public void LesPrisesOntUnNomLisible(string prise, string nom) => Assert.Equal(nom, EtatVentilateur.Traduire(prise));

    [Fact]
    public void LesPompesNeSontPasReglables() => Assert.True(Capteurs.EstPompe("AIO Pump") && Capteurs.EstPompe("CPU Fan #2 / Pump") && !Capteurs.EstPompe("CPU Fan"));

    [Fact]
    public void LesCurseursNeSeContredisentJamais()
    {
        var ligne = new LigneVentilateur("v", "CPU Fan", null);
        Assert.True(ligne.Bios);
        ligne.Performance = true;
        ligne.Personnalise = true;
        Assert.Equal(ReglageVentilateur.Courbe(ProfilVentilateur.Performance), ligne.Reglage().Puissances);
        ligne.Points[2].Puissance = 40;
        Assert.Equal(new[] { 40, 40, 40, 90, 100 }, ligne.Reglage().Puissances);
        ligne.Points[0].Puissance = 95;
        Assert.Equal(new[] { 95, 95, 95, 95, 100 }, ligne.Reglage().Puissances);
    }

    [Fact]
    public void LeDiagnosticSignaleSeulementUnDefaut()
    {
        Assert.Null(InstallationVentilateurs.Evaluer(true, null));
        Assert.Equal(Niveau.Attention, InstallationVentilateurs.Evaluer(true, "x")!.Niveau);
        Assert.Equal(Niveau.Attention, InstallationVentilateurs.Evaluer(false, null)!.Niveau);
    }
}

/// <summary>Le service réel, avec l'exe publié (variable DPC_EXE) : installation, relance après un arrêt brutal, retrait.</summary>
[Collection("Historique")]
public sealed class ServiceVentilateursReelTests : IDisposable
{
    private readonly ITestOutputHelper _sortie;
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    public ServiceVentilateursReelTests(ITestOutputHelper sortie)
    {
        _sortie = sortie;
        Historique.Dossier = _dossier;
        Historique.ProtegerDossier = false;
    }

    public void Dispose() { try { Directory.Delete(_dossier, recursive: true); } catch { } }

    private sealed class FactExePublie : FactAttribute
    {
        public FactExePublie()
        {
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || Environment.GetEnvironmentVariable("DPC_EXE") is null)
                Skip = "Installe un vrai service avec l'exe publié : réservé à la machine jetable de GitHub Actions.";
        }
    }

    private static Process Service() =>
        Process.GetProcessesByName("DepannagePC").Single(p => p.MainModule!.FileName.StartsWith(ReglagesVentilateurs.Dossier));

    private static async Task AttendreAsync(Func<bool> condition, string quoi)
    {
        for (var i = 0; i < 120; i++) { if (condition()) return; await Task.Delay(500); }
        Assert.Fail("Délai dépassé : " + quoi);
    }

    [FactExePublie]
    public async Task LeServiceSInstalleSeRelanceEtSeRetire()
    {
        InstallationVentilateurs.Source = Environment.GetEnvironmentVariable("DPC_EXE")!;
        Assert.Null(InstallationVentilateurs.Etat);
        var reglages = new List<ReglageVentilateur> { new() { Id = "v", Nom = "Essai", Profil = ProfilVentilateur.Silencieux } };
        try
        {
            await InstallationVentilateurs.AppliquerAsync(reglages);
            Assert.Equal(ServiceControllerStatus.Running, InstallationVentilateurs.Etat);
            // Cette machine n'a pas de capteur de température : le service doit le dire et ne rien commander.
            await AttendreAsync(() => ReglagesVentilateurs.LireEtat()?.Alerte is not null, "alerte du service");
            _sortie.WriteLine("Alerte : " + ReglagesVentilateurs.LireEtat()!.Alerte);
            using var premier = Service();
            _sortie.WriteLine($"MESURE service : {premier.PrivateMemorySize64 / 1e6:0} Mo, {premier.TotalProcessorTime.TotalMilliseconds:0} ms de processeur");
            Assert.True(Directory.Exists(Path.Combine(ReglagesVentilateurs.Dossier, "Bibliotheques")), "bibliothèques extraites dans le dossier protégé");

            // Même version : le service continue sans être réinstallé.
            await InstallationVentilateurs.AppliquerAsync(reglages);
            Assert.False(premier.HasExited);

            premier.Kill();
            premier.WaitForExit();
            await AttendreAsync(() => InstallationVentilateurs.Etat == ServiceControllerStatus.Running, "relance après un arrêt brutal");
            Assert.True(InstallationVentilateurs.RedemarrageNecessaire);

            await InstallationVentilateurs.DesactiverAsync();
            Assert.Null(InstallationVentilateurs.Etat);
            Assert.True(Historique.Lire().Single().Annule);
            Assert.False(Directory.Exists(ReglagesVentilateurs.Dossier));
        }
        finally
        {
            foreach (var f in Directory.Exists(ReglagesVentilateurs.Dossier) ? Directory.GetFiles(ReglagesVentilateurs.Dossier, "*.log", SearchOption.AllDirectories) : [])
                _sortie.WriteLine(File.ReadAllText(f));
            if (InstallationVentilateurs.Etat is not null) await InstallationVentilateurs.RetirerAsync();
        }
    }
}
