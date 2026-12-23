using System.IO;
using DepannagePC.Pages;
using DepannagePC.Services;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

[Collection("Historique")]
public sealed class ComplementsTests : IDisposable
{
    private readonly ITestOutputHelper _sortie;
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    public ComplementsTests(ITestOutputHelper sortie)
    {
        _sortie = sortie;
        Historique.Dossier = _dossier;
        Historique.ProtegerDossier = false;
    }

    public void Dispose() { try { Directory.Delete(_dossier, recursive: true); } catch { } }

    // ---------- Conseils matériels ----------

    [Theory]
    [InlineData("F4-3200C16-16GVK", 3200)]
    [InlineData("CMK32GX4M2D3600C18", 3600)]
    [InlineData("M378A1K43CB2-CTD", 0)]
    [InlineData("KF432C16BB/8", 0)]
    [InlineData("", 0)]
    public void LaVitesseEstLueDansLaReference(string reference, int vitesse) => Assert.Equal(vitesse, ConseilsMateriel.VitesseDeReference(reference));

    [Theory]
    [InlineData(2133, 3200, "", false, true)]
    [InlineData(2133, 2133, "F4-3200C16", false, true)]
    [InlineData(2133, 3200, "", true, false)]        // ordinateur portable : pas de réglage possible
    [InlineData(3200, 3200, "", false, false)]
    [InlineData(1600, 3200, "", false, false)]       // MHz au lieu de MT/s
    [InlineData(5200, 5600, "", false, false)]       // écart minime, souvent dû au processeur
    [InlineData(0, 3200, "", false, false)]
    public void LaMemoireBrideeEstSignalee(int actuelle, int annoncee, string reference, bool portable, bool conseil)
    {
        var r = ConseilsMateriel.EvaluerMemoire(new[] { new Barrette(actuelle, annoncee, reference) }, portable);
        Assert.Equal(conseil ? Niveau.Conseil : null, r?.Niveau);
    }

    [Theory]
    [InlineData(60, 144, true)]
    [InlineData(59, 60, false)]
    [InlineData(1, 60, false)]     // 1 : fréquence par défaut, inconnue
    public void LEcranBrideEstSignale(int actuelle, int maximale, bool conseil) =>
        Assert.Equal(conseil, ConseilsMateriel.EvaluerEcran(new("Écran", 1920, 1080, actuelle, maximale)) is not null);

    [Fact]
    public void LesConseilsReelsSeLisentSansErreur()
    {
        foreach (var r in ConseilsMateriel.Diagnostiquer()) _sortie.WriteLine($"{r.Titre} | {r.Detail}");
        _sortie.WriteLine("Démarrage : " + DureeDemarrage.Diagnostiquer()?.Detail);
        foreach (var (nom, valeur) in Rapport.LireMateriel()) _sortie.WriteLine($"{nom} : {valeur}");
    }

    // ---------- Durée du démarrage ----------

    [Fact]
    public void LesRalentisseursSontNommes()
    {
        const string xml = "<Event xmlns='x'><EventData><Data Name='Name'>a.exe</Data><Data Name='FriendlyName'>Logiciel A</Data><Data Name='TotalTime'>8200</Data></EventData></Event>";
        var lent = DureeDemarrage.LireRalentisseur(xml)!;
        Assert.Equal(new Ralentisseur("Logiciel A", 8.2), lent);
        Assert.Equal("a.exe", DureeDemarrage.LireRalentisseur(xml.Replace("Logiciel A", ""))!.Nom);
        Assert.Null(DureeDemarrage.LireRalentisseur(xml.Replace("8200", "200")));
        var r = DureeDemarrage.Evaluer(150, new[] { lent, lent });
        Assert.Equal(Niveau.Attention, r.Niveau);
        Assert.Contains("Logiciel A (8 s).", r.Detail);
        Assert.Equal(Niveau.Ok, DureeDemarrage.Evaluer(45, []).Niveau);
    }

    // ---------- Test de charge ----------

    private static Task<ResultatTest> Tester(Func<float?> lire, double secondes = 1, CancellationToken arret = default) =>
        TestCharge.LancerAsync(lire, TimeSpan.FromSeconds(secondes), TimeSpan.FromMilliseconds(50), null, arret);

    [Fact]
    public async Task LeTestCompletSeTermineSansErreurDeCalcul()
    {
        var r = await Tester(() => 60, 3);
        Assert.Equal((FinTest.Complet, 0L), (r.Fin, r.Erreurs));
        Assert.Equal(Niveau.Ok, TestCharge.Evaluer(r with { Ralentissement = 0 }).Niveau);
    }

    [Fact]
    public async Task LeTestSArreteSIlFaitTropChaud()
    {
        var t = 80f;
        var r = await Tester(() => t += 5, 60);
        Assert.Equal(FinTest.TropChaud, r.Fin);
        Assert.True(r.Secondes < 10);
        Assert.Equal(Niveau.Probleme, TestCharge.Evaluer(r).Niveau);
        // 95 °C tenus : arrêt après quelques lectures, pas à la première.
        var lectures = 0;
        r = await Tester(() => lectures++ == 0 ? 60 : 96, 60);
        Assert.Equal(FinTest.TropChaud, r.Fin);
        Assert.InRange(lectures, 10, 12);
    }

    [Fact]
    public async Task LeTestSArreteSansTemperatureOuSurDemande()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Tester(() => null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Tester(() => 97));
        var lectures = 0;
        Assert.Equal(FinTest.TemperaturePerdue, (await Tester(() => lectures++ < 3 ? 60 : null, 60)).Fin);
        using var arret = new CancellationTokenSource(300);
        Assert.Equal(FinTest.Arrete, (await Tester(() => 60, 60, arret.Token)).Fin);
    }

    [Fact]
    public void LeRalentissementEtLesErreursSontInterpretes()
    {
        var releves = Enumerable.Range(0, 20).Select(i => ((double)i, i < 10 ? i * 100L : 1000 + (i - 10) * 50L)).ToList();
        Assert.Equal(50, TestCharge.Ralentir(releves), 1);
        var bon = new ResultatTest(FinTest.Complet, 180, 40, 75, 5, 0);
        Assert.Equal(Niveau.Ok, TestCharge.Evaluer(bon).Niveau);
        Assert.Equal(Niveau.Attention, TestCharge.Evaluer(bon with { Maximum = 92 }).Niveau);
        Assert.Contains("50 %", TestCharge.Evaluer(bon with { Ralentissement = 50 }).Detail);
        Assert.Equal(Niveau.Probleme, TestCharge.Evaluer(bon with { Erreurs = 1 }).Niveau);
        Assert.Equal(Niveau.Info, TestCharge.Evaluer(bon with { Fin = FinTest.Arrete }).Niveau);
    }

    // ---------- Rapport ----------

    [Fact]
    public void LeRapportProtegeLesTextesEtClasseLesResultats()
    {
        var html = Rapport.EnHtml("PC-TEST", new(2026, 12, 23, 10, 0, 0), new[] { ("Processeur", "A <b>") }, new ResultatDiagnostic[]
            { new(Niveau.Ok, "Pare-feu actif", "x"), new(Niveau.Probleme, "<script>alert(1)</script>", "y"), new(Niveau.Conseil, "Mémoire", "z") });
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("A &lt;b&gt;", html);
        Assert.True(html.IndexOf("À corriger (1)") < html.IndexOf("Conseil (1)") && html.IndexOf("Conseil (1)") < html.IndexOf("Bon (1)"));
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "rapport.html"), html);
    }

    // ---------- Logiciels en lot ----------

    [Fact]
    public void LesLogicielsDejaPresentsNeSeCochentPas()
    {
        Assert.Equal(LogicielsProposes.Catalogue.Count, LogicielsProposes.Catalogue.Select(l => l.Id).Distinct().Count());
        Assert.True(Winget.Contient(["TheDocumentFoundation.Libre…"], "TheDocumentFoundation.LibreOffice"));
        Assert.False(Winget.Contient(["7zip.7zip.Alpha"], "7zip.7zip"));
        var ligne = LigneInstallation.De(LogicielsProposes.Catalogue[0], installe: true);
        Assert.False(ligne.Modifiable);
        Assert.False(LigneInstallation.De(LogicielsProposes.Catalogue[0], installe: false).Selectionne);
    }

    [Fact]
    public async Task UnLogicielInconnuNEstJamaisDesinstalle() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => LogicielsProposes.DesinstallerAsync(new Changement { Donnees = { ["id"] = "Autre.Logiciel" } }));

    private static bool SansWinget => !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe"));

    [FactMachineJetable]
    public async Task LeCatalogueExisteDansWinget()
    {
        if (SansWinget) { _sortie.WriteLine("winget absent : non vérifié"); return; }
        var absents = new List<string>();
        foreach (var l in LogicielsProposes.Catalogue)
        {
            var code = await Winget.ExecuterAsync($"show --id \"{l.Id}\" -e --source winget --accept-source-agreements --disable-interactivity");
            _sortie.WriteLine($"{l.Id} : 0x{code:X8}");
            if (code != 0) absents.Add(l.Id);
        }
        Assert.Empty(absents);
    }

    [FactMachineJetable]
    public async Task UnLogicielReelEstInstallePuisRetire()
    {
        if (SansWinget) { _sortie.WriteLine("winget absent : non vérifié"); return; }
        var l = LogicielsProposes.Catalogue.Single(x => x.Id == "Audacity.Audacity");
        await LogicielsProposes.InstallerAsync(l);
        Assert.True(Winget.Contient(await Winget.ListerIdsInstallesAsync(), l.Id));
        Assert.Empty((await Historique.AnnulerToutAsync()).Erreurs);
        Assert.False(Winget.Contient(await Winget.ListerIdsInstallesAsync(), l.Id));
    }
}
