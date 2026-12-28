using System.Diagnostics;
using System.IO;
using System.Net;
using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

/// <summary>Parcours, logiciels retirés, nettoyage et mesures : calculs purs, puis essais réels sur Windows.</summary>
[Collection("Historique")]
public sealed class ParcoursTests : IDisposable
{
    private readonly ITestOutputHelper _sortie;
    // Pas dans Temp : son chemin court (RUNNER~1) diffère du chemin réel, ce que la suppression sûre refuse.
    private readonly string _dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    public ParcoursTests(ITestOutputHelper sortie)
    {
        _sortie = sortie;
        Historique.Dossier = Path.Combine(_dossier, "donnees");
        Historique.ProtegerDossier = false;
    }

    public void Dispose()
    {
        try { Directory.Delete(_dossier, recursive: true); } catch { }
    }

    private static ProgrammeInstalle P(string nom) => new() { Nom = nom };

    // ---------- Avis sur les logiciels ----------

    [Theory]
    [InlineData("Avast Free Antivirus", Avis.Antivirus)]
    [InlineData("ESET Security", Avis.Antivirus)]
    [InlineData("Preset Manager", Avis.Aucun)]
    [InlineData("IObit Driver Booster 11", Avis.Retirer)]
    [InlineData("McAfee WebAdvisor", Avis.Verifier)]
    [InlineData("Driver Easy 6.1", Avis.Verifier)]
    [InlineData("IObit Uninstaller 13", Avis.Verifier)]
    [InlineData("Restoro", Avis.Retirer)]
    [InlineData("McAfee LiveSafe", Avis.Antivirus)]
    [InlineData("Skype version 8.110", Avis.Retirer)]
    [InlineData("Skype for Business 2016", Avis.Garder)]
    [InlineData("Java 7 Update 80", Avis.Retirer)]
    [InlineData("Java 8 Update 431", Avis.Aucun)]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64)", Avis.Garder)]
    [InlineData("VLC media player", Avis.Aucun)]
    public void AvisSurUnLogiciel(string nom, Avis attendu) => Assert.Equal(attendu, ProgrammesInstalles.Evaluer(nom).Avis);

    [Fact]
    public void LesComposantsCachesParWindowsNeSontPasListes()
    {
        static ProgrammeInstalle? Lire(params (string, object)[] v) => ProgrammesInstalles.Interpreter(n => v.FirstOrDefault(x => x.Item1 == n).Item2);
        Assert.Null(Lire(("DisplayName", "Composant"), ("UninstallString", "x"), ("SystemComponent", 1)));
        Assert.Null(Lire(("DisplayName", "Correctif"), ("UninstallString", "x"), ("ParentKeyName", "Office")));
        Assert.Null(Lire(("DisplayName", "Reste sans désinstalleur")));
        var p = Lire(("DisplayName", "Appli"), ("UninstallString", "x"), ("InstallDate", "20250302"), ("EstimatedSize", 2048), ("URLInfoAbout", "file:///c:/x.exe"), ("HelpLink", "https://exemple.fr"))!;
        Assert.Equal((new DateTime(2025, 3, 2), 2.0, "https://exemple.fr/"), (p.InstalleLe, p.TailleMo, p.Site));
    }

    // ---------- Logiciels retirés ----------

    [Fact]
    public void UneMiseAJourNEstPasUnRetrait()
    {
        LogicielNote[] avant = { new("7-Zip 24.09 (x64)", null), new("Avast Free Antivirus", null), new("Java 7 Update 80", null), new("Java 8 Update 431", null), new("VLC", null) };
        var retires = RetraitLogiciels.Comparer(avant, new[] { P("7-Zip 25.01 (x64)"), P("Java 8 Update 431"), P("VLC"), P("Nouveau") });
        Assert.Equal(new[] { "Avast Free Antivirus", "Java 7 Update 80" }, retires.Select(r => r.Nom));
    }

    [Fact]
    public async Task UnLogicielRetireEstNoteMaisPasAnnulable()
    {
        Parcours.Commencer("", new Mesure(), new[] { P("Avast"), P("VLC") });
        Assert.Equal(new[] { "Avast" }, RetraitLogiciels.Constater(new[] { P("VLC") }));
        Assert.Empty(RetraitLogiciels.Constater(new[] { P("VLC") }));   // noté une seule fois

        var note = Assert.Single(Historique.Lire());
        Assert.False(note.Annulable);
        await Historique.AnnulerAsync(note.Id);
        Assert.Empty((await Historique.AnnulerToutAsync()).Erreurs);
        Assert.False(Historique.Lire().Single().Annule);
    }

    // ---------- Avancement ----------

    [Fact]
    public void LAvancementSurvitALaFermeture()
    {
        Parcours.Commencer("  Il rame ", new Mesure { Processus = 200 }, new[] { P("VLC") });
        Parcours.Marquer("observer", EtatEtape.Faite);
        Parcours.Marquer("retirer", EtatEtape.Passee);

        // Changer de dossier force une vraie relecture du fichier, comme après un redémarrage.
        var dossier = Historique.Dossier;
        Historique.Dossier = Path.Combine(_dossier, "autre");
        Assert.Null(Parcours.Courant);
        Historique.Dossier = dossier;

        var c = Parcours.Courant!;
        Assert.Equal(("Il rame", 200, "VLC"), (c.Probleme, c.Avant!.Processus, c.Logiciels.Single().Nom));
        Assert.Equal((EtatEtape.Faite, EtatEtape.Passee, EtatEtape.AFaire), (c.Etat("observer"), c.Etat("retirer"), c.Etat("alleger")));
        Parcours.Terminer();
        Assert.Null(Parcours.Courant);
    }

    [Fact]
    public void LeRedemarrageEstReconnu()
    {
        Assert.False(Parcours.ARedemarreDepuis(null));
        Assert.False(Parcours.ARedemarreDepuis(DateTime.Now));
        Assert.True(Parcours.ARedemarreDepuis(DateTime.Now.AddYears(-1)));
    }

    [Fact]
    public void ChaqueEtapeMeneAUnEcranConnu()
    {
        Assert.Equal(Enumerable.Range(1, Parcours.Etapes.Count), Parcours.Etapes.Select(e => e.Numero));
        Assert.All(Parcours.Etapes.SelectMany(e => e.Ecrans), e => Assert.Contains(e.Page, new[] { "diagnostic", "logiciels", "startup", "debloat", "nettoyage", "misesajour", "repair", "pilotes", "bilan" }));
    }

    // ---------- Mesures ----------

    [Fact]
    public void LesPetitesVariationsNeSontPasDesGains()
    {
        var a = new Mesure { MemoireUtiliseeGo = 6, Processus = 180, Processeur = 5, ProgrammesDemarrage = 9, EspaceLibreGo = 40 };
        var b = new Mesure { MemoireUtiliseeGo = 5.9, Processus = 150, Processeur = 12, ProgrammesDemarrage = 9, EspaceLibreGo = 48, DemarrageSecondes = 20 };
        Assert.Equal(new[] { Evolution.Pareil, Evolution.Mieux, Evolution.MoinsBien, Evolution.Pareil, Evolution.Mieux }, Mesures.Comparer(a, b).Select(l => l.Evolution));
    }

    [Fact]
    public void LeGainDuRedemarrageEstSignale()
    {
        Assert.Null(Mesures.Reserve(new Mesure { AllumeDepuisHeures = 5 }));
        Assert.Contains("3 jour", Mesures.Reserve(new Mesure { AllumeDepuisHeures = 72 }));
    }

    [Fact]
    public void LaDureeDuDemarrageEstLueDansLEvenement() =>
        Assert.Equal(48.25, DureeDemarrage.LireDuree("<Event xmlns='x'><EventData><Data Name='MainPathBootTime'>20000</Data><Data Name='BootTime'>48250</Data></EventData></Event>"));

    [Fact]
    public async Task MesureReelle()
    {
        var m = await Mesures.ReleverAsync();
        _sortie.WriteLine($"{m.MemoireUtiliseeGo:0.0}/{m.MemoireTotaleGo:0.0} Go, {m.Processus} processus, {m.Processeur:0} %, {m.ProgrammesDemarrage} au démarrage, {m.EspaceLibreGo:0} Go libres, démarrage {m.DemarrageSecondes?.ToString() ?? "inconnu"}");
        Assert.InRange(m.MemoireUtiliseeGo, 0.2, m.MemoireTotaleGo);
        Assert.True(m.Processus > 20 && m.EspaceLibreGo > 0);
    }

    // ---------- Nettoyage ----------

    private static string Vieux(string fichier, int jours = 10)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);
        File.WriteAllText(fichier, "contenu");
        File.SetCreationTime(fichier, DateTime.Now.AddDays(-jours));
        File.SetLastWriteTime(fichier, DateTime.Now.AddDays(-jours));
        return fichier;
    }

    [Fact]
    public void LeNettoyageNeSuitPasLesLiensEtLaisseLeRecent()
    {
        var temp = Path.Combine(_dossier, "Temp");
        var vieux = Vieux(Path.Combine(temp, "sous", "vieux.txt"));
        var recent = Vieux(Path.Combine(temp, "recent.txt"), jours: 0);
        var ouvert = Vieux(Path.Combine(temp, "ouvert.txt"));
        var dotnet = Vieux(Path.Combine(temp, ".net", "Appli", "lib.dll"));
        var precieux = Vieux(Path.Combine(_dossier, "ailleurs", "precieux.txt"));
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(temp, "piege")}\" \"{Path.GetDirectoryName(precieux)}\"") { CreateNoWindow = true })!) p.WaitForExit();
        Assert.True(Directory.Exists(Path.Combine(temp, "piege")));
        Directory.SetCreationTime(Path.Combine(temp, "sous"), DateTime.Now.AddDays(-10));

        long libere;
        using (new FileStream(ouvert, FileMode.Open, FileAccess.Read, FileShare.Read)) libere = Nettoyage.Vider(temp, DateTime.Now.AddDays(-2));

        Assert.Equal(7, libere);   // un seul fichier de 7 octets
        Assert.False(File.Exists(vieux));
        Assert.False(Directory.Exists(Path.Combine(temp, "sous")));
        Assert.All(new[] { recent, ouvert, dotnet, precieux }, f => Assert.True(File.Exists(f), f));
        // Même en visant directement le fichier à travers le lien, la suppression est refusée.
        Assert.False(FichiersProteges.Supprimer(Path.Combine(temp, "piege", "precieux.txt"), temp));
        Assert.True(File.Exists(precieux));
        Directory.Delete(Path.Combine(temp, "piege"));
    }

    [Fact]
    public void MesureDuNettoyageReelle()
    {
        foreach (var c in Nettoyage.Mesurer()) _sortie.WriteLine($"{c.Nom} : {c.TailleTexte}, coché : {c.Selectionne}");
        Assert.All(Nettoyage.Mesurer().Where(c => c.Id is Nettoyage.Corbeille or "memoire"), c => Assert.False(c.Selectionne));
    }

    [Fact]
    public void ListeReelleDesLogiciels()
    {
        var liste = ProgrammesInstalles.Lister();
        foreach (var p in liste.Take(40)) _sortie.WriteLine($"{p.AvisTexte,-14} {p.Nom} | {p.TailleTexte} | {p.DateTexte}");
        Assert.NotEmpty(liste);
    }

    // ---------- Démarrage : applis du Store ----------

    [Fact]
    public async Task UneAppliDuStoreSeDesactiveEtSeRetablit()
    {
        const string famille = "DepannagePC.Essai_abc123";
        const string chemin = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\" + famille;
        // Un autre test a pu restreindre la liste blanche : ici, on vérifie la vraie.
        Historique.RetablirListeBlanche();
        using (var k = Registry.CurrentUser.CreateSubKey(chemin + @"\Lancement")) k.SetValue("State", 2, RegistryValueKind.DWord);
        try
        {
            var entree = Demarrage.Lister().Single(e => e.CleApprouve.Contains(famille));
            Assert.True(entree is { Active: true, Nom: "Essai", Modifiable: true });
            Demarrage.DefinirEtat(entree, false);
            Assert.Equal(1, Registry.CurrentUser.OpenSubKey(chemin + @"\Lancement")!.GetValue("State"));
            await Historique.AnnulerAsync(Historique.Lire().Last().Id);
            Assert.Equal(2, Registry.CurrentUser.OpenSubKey(chemin + @"\Lancement")!.GetValue("State"));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(chemin); }
    }

    [Theory]
    [InlineData(@"S-1-5-21-1_Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\A_b\T", "State", true)]
    [InlineData(@"S-1-5-21-1_Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\A_b\T", "Autre", false)]
    [InlineData(@"S-1-5-21-1_Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\A_b", "State", false)]
    [InlineData(@"S-1-5-21-1_Classes\CLSID\A\B", "State", false)]
    public void SeulLInterrupteurDuStoreEstModifiable(string cle, string nom, bool attendu) => Assert.Equal(attendu, Demarrage.EstTacheStore(cle, nom));

    [Fact]
    public void LeNomDuCompteNInfluencePasLeClassement() =>
        Assert.Equal(Classement.Facultatif, Demarrage.Classer("Outil", @"C:\Users\Nero\AppData\outil.exe"));

    // ---------- Antivirus ----------

    [Fact]
    public void LeRelaisDeDefenderEstControle()
    {
        var avast = new ProduitAntivirus("Avast", 0x41000, false);
        var defender = new ProduitAntivirus("Windows Defender", 0x61100, true);
        Assert.Contains("est actif", Antivirus.ConstaterRelais(new[] { defender }));
        Assert.Contains("Avast", Antivirus.ConstaterRelais(new[] { avast, defender with { Etat = 0x60100 } }));
        Assert.Contains("Redémarre", Antivirus.ConstaterRelais(new[] { defender with { Etat = 0x60100 } }));
    }

    // ---------- Téléchargements ----------

    [Fact]
    public async Task UnFichierModifieEstRejete()
    {
        using var serveur = new HttpListener();
        serveur.Prefixes.Add("http://localhost:58231/");
        serveur.Start();
        var reponse = Task.Run(async () =>
        {
            var c = await serveur.GetContextAsync();
            await c.Response.OutputStream.WriteAsync("faux outil"u8.ToArray());
            c.Response.Close();
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => Telechargement.TelechargerAsync("http://localhost:58231/o.zip", new string('0', 64), "o.zip"));
        await reponse;
        Assert.Empty(Directory.GetFiles(Path.Combine(Historique.Dossier, "Telechargements")));
    }

    /// <summary>Téléchargement et ouverture réels, seulement sur GitHub Actions.</summary>
    [Fact]
    public Task BCUninstallerSOuvrePourDeVrai() => OuvrirPourDeVrai(OutilPortable.BCUninstaller);

    /// <summary>
    /// Lancement manuel seulement, pour ne pas solliciter le site de l'auteur à chaque compilation. Il refuse
    /// parfois les téléchargements automatiques : l'essai le note, et l'application propose alors sa page officielle.
    /// </summary>
    [Fact]
    public async Task SnappySOuvrePourDeVrai()
    {
        if (Environment.GetEnvironmentVariable("DPC_CAPTURES") != "true") return;
        try { await OuvrirPourDeVrai(OutilPortable.Snappy); }
        catch (TelechargementRefuseException ex) { _sortie.WriteLine("SNAPPY NON ESSAYÉ : " + ex.Message); }
        using var client = new System.Net.Http.HttpClient();
        using var page = await client.GetAsync(OutilPortable.Snappy.Site);
        _sortie.WriteLine($"PAGE SNAPPY {(int)page.StatusCode} {page.RequestMessage?.RequestUri}");
    }

    private async Task OuvrirPourDeVrai(OutilPortable outil)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;
        var chrono = Stopwatch.StartNew();
        await outil.PreparerAsync();
        _sortie.WriteLine($"{outil.Nom} téléchargé, vérifié et extrait en {chrono.Elapsed.TotalSeconds:0} s");
        using (var processus = outil.Ouvrir())
        {
            while (processus.MainWindowHandle == IntPtr.Zero && !processus.HasExited && chrono.Elapsed < TimeSpan.FromMinutes(3))
            {
                await Task.Delay(500);
                processus.Refresh();
            }
            Assert.False(processus.HasExited, outil.Nom + " s'est fermé tout seul.");
            Assert.NotEqual(IntPtr.Zero, processus.MainWindowHandle);
            _sortie.WriteLine("Fenêtre : " + processus.MainWindowTitle);
            processus.Kill(entireProcessTree: true);
            await processus.WaitForExitAsync();
        }
        await Task.Delay(1000);   // Windows relâche les fichiers juste après
        OutilPortable.ToutSupprimer();
        Assert.False(outil.EstPret);
    }
}
