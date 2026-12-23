using System.Xml.Linq;
using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;

namespace DepannagePC.Tests;

public class DiagnosticTests
{
    private static Incident[] Repeter(GenrePlantage genre, int nombre, string info = "") =>
        Enumerable.Range(0, nombre).Select(i => new Incident(genre, DateTime.Now.AddDays(-i), info)).ToArray();

    [Fact]
    public void SansIncidentLePcEstStable()
    {
        var r = Assert.Single(Plantages.Evaluer(Array.Empty<Incident>()));
        Assert.Equal(Niveau.Ok, r.Niveau);
    }

    [Theory]
    [InlineData(1, Niveau.Attention)]
    [InlineData(2, Niveau.Probleme)]
    public void EcransBleus(int nombre, Niveau attendu)
    {
        var r = Assert.Single(Plantages.Evaluer(Repeter(GenrePlantage.EcranBleu, nombre, "0x00000116 (0x1, 0x2, 0x3, 0x4)")));
        Assert.Equal(attendu, r.Niveau);
        Assert.Contains("0x116", r.Detail);
        Assert.Contains("carte graphique", r.Detail);
    }

    [Fact]
    public void LesIncidentsIsolesNAlarmentPas()
    {
        var incidents = Repeter(GenrePlantage.ArretBrutal, 2).Concat(Repeter(GenrePlantage.MaterielCorrige, 9))
            .Concat(Repeter(GenrePlantage.Appli, 2, "jeu.exe")).ToArray();
        Assert.Equal(Niveau.Ok, Assert.Single(Plantages.Evaluer(incidents)).Niveau);
    }

    [Fact]
    public void UnProgrammeQuiPlanteSouventEstNomme()
    {
        var r = Assert.Single(Plantages.Evaluer(Repeter(GenrePlantage.Appli, 3, "jeu.exe")));
        Assert.Contains("jeu.exe (3 fois, ", r.Detail);
    }

    [Theory]
    [InlineData("0x0000009f (0x3, 0x4)", 0x9Fu)]
    [InlineData("159", 159u)]
    [InlineData("", null)]
    public void CodeEcranBleu(string texte, uint? attendu) => Assert.Equal(attendu, Plantages.LireCode(texte));

    [Fact]
    public void LesPeripheriquesDesactivesOuDebranchesNeSontPasDesErreurs() =>
        Assert.Equal(Niveau.Ok, Pilotes.Evaluer(new PeripheriqueEnErreur[] { new("A", 22), new("B", 45) }, null).Niveau);

    [Fact]
    public void UnPiloteManquantRenvoieVersLEcranPilotes()
    {
        var (nom, adresse) = Pilotes.ChercherFabricant("To Be Filled By O.E.M.", "Micro-Star International Co., Ltd.");
        var r = Pilotes.Evaluer(new PeripheriqueEnErreur[] { new("Wi-Fi", 28, "Net") }, nom);
        Assert.Equal(Niveau.Probleme, r.Niveau);
        Assert.Equal("pilotes", r.Page);
        Assert.Contains("site MSI", r.Detail);
        Assert.StartsWith("https://www.msi.com/", adresse);
    }

    [Theory]
    [InlineData("HP", "HP")]
    [InlineData("HP Inc.", "HP")]
    [InlineData("Dell Inc.", "Dell")]
    [InlineData("ASUSTeK COMPUTER INC.", "ASUS")]
    [InlineData("Microsoft Surface", "Microsoft Surface")]
    [InlineData("Microsoft Corporation", null)]
    [InlineData("HPX Systems", null)]
    [InlineData("", null)]
    public void Fabricant(string marque, string? attendu) => Assert.Equal(attendu, Pilotes.ChercherFabricant(marque).nom);

    [Theory]
    [InlineData(0, null, null, Niveau.Ok)]
    [InlineData(5, null, null, Niveau.Info)]
    [InlineData(0, 40, null, Niveau.Ok)]
    [InlineData(0, 85, null, Niveau.Attention)]
    [InlineData(0, 97, null, Niveau.Probleme)]
    [InlineData(1, 10, null, Niveau.Attention)]
    [InlineData(2, 10, null, Niveau.Probleme)]
    [InlineData(0, 10, 3, Niveau.Attention)]
    public void SanteDesDisques(int sante, int? usure, int? erreurs, Niveau attendu) =>
        Assert.Equal(attendu, SanteMateriel.EvaluerDisque(new("SSD", sante, usure, 1200, (ulong?)erreurs)).Niveau);

    [Theory]
    [InlineData(48000, Niveau.Ok)]
    [InlineData(27000, Niveau.Attention)]
    [InlineData(15000, Niveau.Probleme)]
    public void Batterie(int actuelle, Niveau attendu)
    {
        var rapport = XDocument.Parse($"""
            <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012"><Batteries><Battery>
              <Id>X</Id><DesignCapacity>50000</DesignCapacity><FullChargeCapacity>{actuelle}</FullChargeCapacity><CycleCount>120</CycleCount>
            </Battery></Batteries></BatteryReport>
            """);
        var r = SanteMateriel.EvaluerBatterie(Assert.Single(SanteMateriel.LireRapport(rapport)));
        Assert.Equal(attendu, r.Niveau);
        Assert.Contains("120 cycles", r.Detail);
    }

    [Fact]
    public void SeulesLesOptionsDHorlogeActivesSontRetenues()
    {
        var lignes = new[] { "identificateur          {current}", "useplatformclock        Oui", "disabledynamictick      Yes", "useplatformtick         Non", "nx                      OptIn" };
        Assert.Equal(new[] { "useplatformclock", "disabledynamictick" }, ReglagesSuspects.OptionsActives(lignes));
    }

    [Fact]
    public void ModeDAlimentation() => Assert.Equal(Guid.Parse("a1841308-3541-4fab-bc81-f71556f20b4a"),
        ReglagesSuspects.LireMode(new[] { "GUID du mode de gestion de l'alimentation : a1841308-3541-4fab-bc81-f71556f20b4a  (Économies d'énergie)" }));

    [Fact]
    public async Task UneAnnulationTrafiqueeEstRefusee()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => ReglagesSuspects.AnnulerOptionDemarrageAsync(
            new Changement { Donnees = { ["option"] = "testsigning" } }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ReglagesSuspects.AnnulerModeAlimentationAsync(
            new Changement { Donnees = { ["ancien"] = "x & calc" } }, forcer: true));
        Assert.False(ReglagesSuspects.EstOperationConnue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled"));
        Assert.True(ReglagesSuspects.EstOperationConnue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification"));
    }

    [Theory]
    [InlineData(8, "chrome", Niveau.Ok, "")]
    [InlineData(40, "TiWorker", Niveau.Attention, "travail normal")]
    [InlineData(40, "xmrig", Niveau.Attention, "analyse antivirus")]
    public void ActiviteAuRepos(double total, string programme, Niveau attendu, string extrait)
    {
        var r = ActiviteRepos.Evaluer(total, new[] { new PartProcesseur(programme, total) });
        Assert.Equal(attendu, r.Niveau);
        Assert.Contains(extrait, r.Detail);
    }

    [Theory]
    [InlineData(300, 2000, Niveau.Ok)]
    [InlineData(100, 1000, Niveau.Ok)]
    [InlineData(30, 250, Niveau.Attention)]
    [InlineData(26, 161, Niveau.Attention)]
    [InlineData(20, 250, Niveau.Probleme)]
    [InlineData(8, 64, Niveau.Probleme)]
    public void EspaceDisque(long libreGo, long tailleGo, Niveau attendu) =>
        Assert.Equal(attendu, Diagnostic.EvaluerEspace(libreGo * 1_000_000_000, tailleGo * 1_000_000_000).Niveau);

    [Theory]
    [InlineData(500, 2000, false)]   // beaucoup de place
    [InlineData(10, 2000, true)]
    [InlineData(1, 16, false)]       // partition de récupération
    public void AutreDisque(long libreGo, long tailleGo, bool alerte) =>
        Assert.Equal(alerte, Diagnostic.EvaluerAutreDisque("D:", "", libreGo * 1_000_000_000, tailleGo * 1_000_000_000) is not null);

    [Theory]
    [InlineData(26200, "Core", 10, Niveau.Ok)]
    [InlineData(26100, "Professional", 10, Niveau.Probleme)]   // 24H2 : fini pour les particuliers…
    [InlineData(26100, "Enterprise", 10, Niveau.Ok)]           // … mais pas pour les entreprises
    [InlineData(29999, "Core", 10, Niveau.Ok)]                 // plus récent que l'appli
    [InlineData(19045, "Core", 10, Niveau.Attention)]
    [InlineData(19045, "Core", 300, Niveau.Probleme)]
    public void VersionDeWindows(int build, string edition, int joursDepuisMiseAJour, Niveau attendu)
    {
        var jour = new DateTime(2026, 12, 21);
        Assert.Equal(attendu, WindowsAJour.Evaluer(new(build, edition, false, jour.AddDays(-joursDepuisMiseAJour)), jour)[0].Niveau);
    }

    [Theory]
    [InlineData("EnterpriseS", false)]
    [InlineData("ServerDatacenter", true)]
    public void LesEditionsAPartNeSontJugeesQueSurLeursMisesAJour(string edition, bool serveur)
    {
        var jour = new DateTime(2026, 12, 21);
        Assert.Equal("Mises à jour en retard", Assert.Single(WindowsAJour.Evaluer(new(19044, edition, serveur, jour.AddDays(-90)), jour)).Titre);
    }

    [Theory]
    [InlineData(2, 0, null, Niveau.Ok)]
    [InlineData(2, 2, null, Niveau.Probleme)]
    [InlineData(2, 4, null, Niveau.Attention)]
    [InlineData(2, 7, "Suite X", Niveau.Ok)]
    public void PareFeu_(int utilises, int coupes, string? autre, Niveau attendu) =>
        Assert.Equal(attendu, PareFeu.Evaluer(utilises, coupes, autre is null ? Array.Empty<string>() : new[] { autre }).Niveau);

    [Theory]
    [InlineData(0x61100, Niveau.Ok)]         // actif, à jour
    [InlineData(0x61110, Niveau.Attention)]  // actif, signatures anciennes
    [InlineData(0x60100, Niveau.Probleme)]   // arrêté
    [InlineData(0x62100, Niveau.Probleme)]   // en pause
    [InlineData(0x63100, Niveau.Probleme)]   // licence expirée
    public void Antivirus(int etat, Niveau attendu) =>
        Assert.Equal(attendu, Diagnostic.EvaluerAntivirus(new[] { ("X", etat) }).Niveau);

    [Fact]
    public void UnPicDeTemperatureNAlarmePas() =>
        Assert.Equal(Niveau.Ok, Diagnostic.EvaluerTemperature(new[] { 52f, 95f, 55f, 54f, 91f }).Niveau);

    [Fact]
    public void UnPeripheriqueSecondaireNEstPasUneUrgence()
    {
        Assert.Equal(Niveau.Attention, Pilotes.Evaluer(new PeripheriqueEnErreur[] { new("Périphérique PCI", 28) }, null).Niveau);
        Assert.Equal(Niveau.Attention, Pilotes.Evaluer(new PeripheriqueEnErreur[] { new("VPN", 10, "Net", Logiciel: true) }, null).Niveau);
    }

    [Fact]
    public void UnJournalTropRecentNePermetPasDeConclure() =>
        Assert.Equal(Niveau.Info, Assert.Single(Plantages.Evaluer(Array.Empty<Incident>(), joursCouverts: 2)).Niveau);

    /// <summary>Sur un vrai Windows : aucune des nouvelles lectures ne doit échouer.</summary>
    [Fact]
    public async Task LesLecturesFonctionnentSurCeWindows()
    {
        Assert.NotEmpty(Plantages.Diagnostiquer());
        Assert.NotEmpty(Pilotes.Diagnostiquer());
        Assert.NotEmpty(SanteMateriel.DiagnostiquerDisques());
        Assert.NotEmpty(await ActiviteRepos.DiagnostiquerAsync());
        await ReglagesSuspects.DiagnostiquerAsync();
    }
}
