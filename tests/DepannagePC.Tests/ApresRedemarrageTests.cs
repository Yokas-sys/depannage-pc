using System.IO;
using DepannagePC.Pages;
using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

/// <summary>Étapes qui suivent le redémarrage : mises à jour, réparations, pilotes, réinstallation, bilan.</summary>
[Collection("Historique")]
public sealed class ApresRedemarrageTests : IDisposable
{
    private readonly ITestOutputHelper _sortie;
    private readonly string _dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    /// <summary>Les essais qui modifient Windows ou téléchargent un outil ne tournent que sur GitHub Actions.</summary>
    private static bool SurGitHub => Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    public ApresRedemarrageTests(ITestOutputHelper sortie)
    {
        _sortie = sortie;
        Historique.Dossier = Path.Combine(_dossier, "donnees");
        Historique.ProtegerDossier = false;
    }

    public void Dispose()
    {
        try { Directory.Delete(_dossier, recursive: true); } catch { }
    }

    // ---------- winget ----------

    private static readonly string[] TableauWinget =
    {
        "   -", "   \\",
        "Nom                       ID                    Version    Disponible Source",
        "---------------------------------------------------------------------------",
        "7-Zip 24.09 (x64)         7zip.7zip             24.09      25.01      winget",
        "Outil au nom assez long…  Editeur.UnIdentifia…  1.2.3      1.3.0      winget",
        "Notepad++ (64-bit x64)    Notepad++.Notepad++   < 8.7      8.8.9      winget",
        "3 mises à niveau disponibles.",
        "Les packages suivants ont une mise à niveau disponible, mais nécessitent un ciblage explicite :",
        "Nom     ID              Version Disponible Source",
        "-------------------------------------------------",
        "Discord Discord.Discord 1.0.1   1.0.2      winget",
    };

    [Fact]
    public void LeTableauDeWingetEstLu()
    {
        var lus = Winget.Interpreter(TableauWinget);
        Assert.Equal(new PaquetWinget[]
        {
            new("7-Zip 24.09 (x64)", "7zip.7zip", "24.09", "25.01"),
            new("Outil au nom assez long…", "Editeur.UnIdentifia…", "1.2.3", "1.3.0"),
            new("Notepad++ (64-bit x64)", "Notepad++.Notepad++", "< 8.7", "8.8.9"),
        }, lus);
    }

    [Theory]
    [InlineData("Aucun package installé ne correspond aux critères.")]
    [InlineData("")]
    public void UneReponseSansTableauDonneUneListeVide(string ligne) => Assert.Empty(Winget.Interpreter(new[] { ligne }));

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(unchecked((int)0x8A150109), true, true)]
    [InlineData(unchecked((int)0x8A150101), false, false)]
    [InlineData(-1, false, false)]
    public void LesCodesDeWingetSontCompris(int code, bool reussi, bool redemarrage) =>
        Assert.Equal((reussi, redemarrage), (Winget.Reussi(code), Winget.DemandeRedemarrage(code)));

    // ---------- Mises à jour ----------

    [Fact]
    public void ToutEstAJourNEstDitQueSiCEstVrai()
    {
        Assert.Contains("sont à jour", MisesAJourPage.Resumer(0, Array.Empty<string>()));
        Assert.Equal("Windows : injoignable", MisesAJourPage.Resumer(0, new[] { "Windows : injoignable" }));
        Assert.StartsWith("3 mises à jour", MisesAJourPage.Resumer(3, new[] { "note" }));
    }

    [Fact]
    public async Task LeResultatDeChaqueMiseAJourEstAffiche()
    {
        Parcours.Commencer("", new Mesure(), Array.Empty<ProgrammeInstalle>());
        var bonne = new LigneInstallation("A", "", _ => Task.FromResult(true));
        var ratee = new LigneInstallation("B", "", _ => throw new InvalidOperationException("raison"));
        Assert.True(await bonne.InstallerAsync());
        Assert.False(await ratee.InstallerAsync());
        Assert.True(bonne is { Installee: true, Modifiable: false, Selectionne: false });
        Assert.True(ratee is { Installee: false, Modifiable: true, Selectionne: true });
        Assert.Contains("raison", ratee.Etat);
        Assert.Equal(new[] { "Mise à jour installée : A" }, Parcours.Courant!.Actions);   // un échec n'est pas noté comme fait
        Parcours.Terminer();
    }

    [Fact]
    public async Task RechercheReelleDesLogicielsAMettreAJour()
    {
        try
        {
            foreach (var p in await Winget.ListerMisesAJourAsync()) _sortie.WriteLine($"{p.Nom} | {p.Id} | {p.Version} -> {p.Disponible}");
        }
        catch (InvalidOperationException ex) { _sortie.WriteLine("Refus expliqué : " + ex.Message); }
    }

    /// <summary>Le PC de test peut avoir Windows Update coupé : la recherche doit alors l'expliquer, jamais planter.</summary>
    [Fact]
    public async Task RechercheReelleDansWindowsUpdate()
    {
        if (!SurGitHub) return;
        _sortie.WriteLine("Redémarrage en attente : " + MisesAJourWindows.RedemarrageEnAttente());
        try
        {
            foreach (var m in await MisesAJourWindows.ChercherAsync())
                _sortie.WriteLine($"{m.Titre} | {m.TailleMo:0} Mo | facultative : {m.Facultative} | nouvelle version : {m.NouvelleVersion}");
        }
        catch (InvalidOperationException ex) { _sortie.WriteLine("Refus expliqué : " + ex.Message); }
    }

    [Theory]
    [InlineData("7.0.50", "9.0.9", true)]
    [InlineData("< 8.7", "8.8.9", false)]
    [InlineData("159.0.1", "160.0.2", false)]
    [InlineData("24.09", "25.01", false)]
    [InlineData("inconnue", "2.0", false)]
    public void UneVersionMajeureNEstPasCocheeDOffice(string avant, string apres, bool majeure)
    {
        var p = new PaquetWinget("X", "X.X", avant, apres);
        Assert.Equal((majeure, !majeure), (p.VersionMajeure, LigneInstallation.De(p).Selectionne));
    }

    /// <summary>Installe pour de vrai une petite mise à jour de chaque origine, si la machine de GitHub en propose une.</summary>
    [Fact]
    public async Task InstallationReelle()
    {
        if (!SurGitHub) return;
        var logiciel = (await Winget.ListerMisesAJourAsync()).FirstOrDefault(p => p.Id is "JRSoftware.InnoSetup" or "Kitware.CMake");
        var windows = new List<MiseAJourWindows>();
        try { windows = await MisesAJourWindows.ChercherAsync(); } catch (InvalidOperationException ex) { _sortie.WriteLine(ex.Message); }
        var petite = windows.FirstOrDefault(m => m.TailleMo < 60 && !m.NouvelleVersion);
        var lignes = new List<LigneInstallation>();
        if (logiciel is not null) lignes.Add(LigneInstallation.De(logiciel));
        if (petite is not null) lignes.Add(LigneInstallation.De(petite));
        foreach (var l in lignes)
        {
            await l.InstallerAsync();
            _sortie.WriteLine($"INSTALLATION {l.Nom} : {l.Etat}");
            Assert.True(l.Installee, l.Etat);
        }
    }

    // ---------- Réparation de Windows Update ----------

    [Theory]
    [InlineData(@"SYSTEM\CurrentControlSet\Services\wuauserv", "Start", true)]
    [InlineData(@"SYSTEM\CurrentControlSet\Services\WinDefend", "Start", false)]
    [InlineData(@"SYSTEM\CurrentControlSet\Services\wuauserv", "ImagePath", false)]
    [InlineData(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", true)]
    [InlineData(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "WUServer", false)]
    public void LAnnulationSeLimiteAuxReglagesRepares(string cle, string nom, bool attendu) =>
        Assert.Equal(attendu, ReparationWindowsUpdate.EstOperationConnue(RegistryHive.LocalMachine, cle, nom));

    /// <summary>Coupe Windows Update comme le font certains « optimiseurs », le répare, puis annule les réglages.</summary>
    [Fact]
    public async Task WindowsUpdateCoupeEstRepare()
    {
        if (!SurGitHub) return;
        Historique.RetablirListeBlanche();
        // bits plutôt que wuauserv, que Windows réactive de lui-même au bout de quelques secondes.
        const string service = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\bits", strategie = @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
        _sortie.WriteLine("Blocages d'origine : " + string.Join(", ", ReparationWindowsUpdate.ListerBlocages()));
        await ExecuteurCommande.ExecuterAsync("sc.exe", "config bits start= disabled", ExecuteurCommande.EncodageOem, _ => { }, default);
        await ExecuteurCommande.ExecuterAsync("net.exe", "stop bits /y", ExecuteurCommande.EncodageOem, _ => { }, default);
        Registry.SetValue(strategie, "NoAutoUpdate", 1);
        try
        {
            var blocages = ReparationWindowsUpdate.ListerBlocages();
            Assert.Contains("service désactivé : transfert en arrière-plan", blocages);
            Assert.Contains("mises à jour automatiques désactivées", blocages);
            _sortie.WriteLine("REPARATION " + await ReparationWindowsUpdate.ReparerAsync(l => _sortie.WriteLine("  " + l)));
            Assert.Empty(ReparationWindowsUpdate.ListerBlocages());
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            Assert.Empty(Directory.GetDirectories(Path.Combine(windows, "SoftwareDistribution"), "*.dpc-ancien"));
            _sortie.WriteLine("catroot2 écarté restant : " + Directory.Exists(Path.Combine(windows, "System32", "catroot2.dpc-ancien")));

            // Windows peut changer de lui-même le démarrage de bits : l'annulation demande alors confirmation, donnée ici.
            Assert.Empty((await Historique.AnnulerToutAsync(forcer: true)).Erreurs);
            Assert.Equal((4, 1), ((int)Registry.GetValue(service, "Start", 0)!, (int)Registry.GetValue(strategie, "NoAutoUpdate", 0)!));
        }
        finally
        {
            using var au = Registry.LocalMachine.OpenSubKey(strategie[19..], writable: true);
            au?.DeleteValue("NoAutoUpdate", throwOnMissingValue: false);
            await ExecuteurCommande.ExecuterAsync("sc.exe", "config bits start= demand", ExecuteurCommande.EncodageOem, _ => { }, default);
        }
    }

    // ---------- Réparation de Defender ----------

    [Fact]
    public void LeBilanDeDefenderDitLaVerite()
    {
        var jour = new DateTime(2026, 12, 23);
        Assert.Throws<InvalidOperationException>(() => ReparationDefender.Conclure(null, jour));
        Assert.Throws<InvalidOperationException>(() => ReparationDefender.Conclure(new(false, false, jour), jour));
        Assert.Contains("temps réel", Assert.Throws<InvalidOperationException>(() => ReparationDefender.Conclure(new(true, false, jour), jour)).Message);
        Assert.Contains("à jour", ReparationDefender.Conclure(new(true, true, jour), jour));
        Assert.Contains("anciennes", ReparationDefender.Conclure(new(true, true, jour.AddDays(-20)), jour));
    }

    [Fact]
    public void LaVersionDeDefenderSeCompareEnNombres() =>
        Assert.True(ReparationDefender.NumeroVersion("4.18.25110.5-0") > ReparationDefender.NumeroVersion("4.18.9999.5-0"));

    [Fact]
    public async Task ReparationReelleDeDefender()
    {
        if (!SurGitHub) return;
        _sortie.WriteLine("Avant : " + ReparationDefender.LireEtat());
        try { _sortie.WriteLine("DEFENDER " + await ReparationDefender.ReparerAsync(l => _sortie.WriteLine("  " + l))); }
        catch (InvalidOperationException ex) { _sortie.WriteLine("DEFENDER refus expliqué : " + ex.Message); }
        _sortie.WriteLine("Après : " + ReparationDefender.LireEtat());
    }

    // ---------- Pilotes ----------

    private static PeripheriqueEnErreur Peripherique(string id, params string[] materiels) => new("Périphérique " + id, 28) { Id = id, Materiels = materiels };

    [Fact]
    public void SeulsLesPilotesDesPeripheriquesEnErreurSontChoisis()
    {
        static MiseAJourWindows Pilote(string titre, string materiel) => new(titre, 10, false, false, new object()) { Materiel = materiel };
        var choix = PilotesPage.Choisir(new[] { Peripherique("A", @"PCI\VEN_8086&DEV_15F3"), Peripherique("B") },
            new[] { Pilote("Réseau", @"pci\ven_8086&dev_15f3"), Pilote("Carte graphique qui fonctionne", @"PCI\VEN_10DE&DEV_2684"), Pilote("Sans identifiant", "") });
        Assert.Equal("Réseau", Assert.Single(choix).Titre);
    }

    [Fact]
    public void LesPeripheriquesReparesSontReconnus()
    {
        var repares = PilotesPage.Comparer(new[] { Peripherique("A"), Peripherique("B") }, new[] { Peripherique("B") });
        Assert.Equal(new[] { "Périphérique A" }, repares);
        Assert.Contains("Un périphérique est en erreur", PilotesPage.Resumer(repares, 1));
        Assert.Contains("aucun pilote à installer", PilotesPage.Resumer(Array.Empty<string>(), 0));
    }

    [Fact]
    public async Task RechercheReelleDePilotes()
    {
        foreach (var p in Pilotes.Lister()) _sortie.WriteLine($"EN ERREUR {p.Nom} : {p.Cause} | {string.Join(", ", p.Materiels.Take(2))}");
        _sortie.WriteLine("Fabricant : " + Pilotes.Fabricant());
        if (!SurGitHub) return;
        var pilotes = await MisesAJourWindows.ChercherPilotesAsync();
        _sortie.WriteLine($"PILOTES proposés : {pilotes.Count}");
        foreach (var m in pilotes) _sortie.WriteLine($"  {m.Titre} | {m.Materiel}");
    }

    // ---------- Réinstallation propre ----------

    [Fact]
    public void LIdentifiantEstRetrouveSansSeTromper()
    {
        var installes = new PaquetWinget[] { new("VLC media player", "VideoLAN.VLC", "3", ""), new("Logiciel au nom vraiment…", "E.Long", "1", ""), new("Double", "A.A", "1", ""), new("Double", "B.B", "1", "") };
        Assert.Equal("VideoLAN.VLC", Winget.ChoisirId("vlc media player", installes));
        Assert.Equal("E.Long", Winget.ChoisirId("Logiciel au nom vraiment très long", installes));
        Assert.Null(Winget.ChoisirId("Double", installes));   // ambigu : mieux vaut le site de l'éditeur
        Assert.Null(Winget.ChoisirId("VLC", installes));
    }

    [Fact]
    public void LaListeAReinstallerSurvitAuRedemarrage()
    {
        static ProgrammeInstalle P(string nom) => new() { Nom = nom };
        Parcours.Commencer("", new Mesure(), new[] { P("VLC 3.0.21") });
        Reinstallation.Ajouter(new() { Nom = "VLC 3.0.21", IdWinget = "VideoLAN.VLC" });
        Reinstallation.Suivre(new[] { P("VLC 3.0.21") });
        Assert.False(Reinstallation.EnAttente.Single().Retire);
        Reinstallation.Suivre(Array.Empty<ProgrammeInstalle>());

        // Changer de dossier force une vraie relecture du fichier, comme après un redémarrage.
        var dossier = Historique.Dossier;
        Historique.Dossier = Path.Combine(_dossier, "autre");
        Assert.Null(Parcours.Courant);
        Historique.Dossier = dossier;
        Assert.True(Reinstallation.EnAttente.Single() is { Retire: true, IdWinget: "VideoLAN.VLC" });

        Reinstallation.Suivre(new[] { P("VLC 3.0.23") });   // réinstallé dans une version plus récente
        Assert.Empty(Reinstallation.EnAttente);
        Assert.Contains("VLC", Parcours.Courant!.Actions.Single());
        Parcours.Terminer();
    }

    /// <summary>Installe 7-Zip, retrouve son identifiant, le désinstalle, puis le remet avec le service de l'application.</summary>
    [Fact]
    public async Task ReinstallationReelle()
    {
        if (!SurGitHub) return;
        const string communs = "--silent --accept-source-agreements --disable-interactivity";
        var lignes = ProgrammesInstalles.Lister();
        if (!lignes.Any(p => p.Nom.StartsWith("7-Zip"))) Assert.True(Winget.Reussi(await Winget.InstallerAsync("7zip.7zip")));
        var programme = ProgrammesInstalles.Lister().First(p => p.Nom.StartsWith("7-Zip"));
        var logiciel = await Reinstallation.PreparerAsync(programme);
        _sortie.WriteLine($"REINSTALLATION {programme.Nom} -> {logiciel.IdWinget}");
        Assert.Equal("7zip.7zip", logiciel.IdWinget);
        Reinstallation.Ajouter(logiciel);
        await Winget.ExecuterAsync($"uninstall --id 7zip.7zip -e {communs}", l => _sortie.WriteLine("  " + l));
        Reinstallation.Suivre(ProgrammesInstalles.Lister());
        Assert.True(logiciel.Retire);
        await Reinstallation.ReinstallerAsync(logiciel);
        Assert.Contains(ProgrammesInstalles.Lister(), p => p.Nom.StartsWith("7-Zip"));
        Assert.Empty(Reinstallation.EnAttente);
    }

    // ---------- Bilan ----------

    [Fact]
    public void LeBilanNOublieRienEtNInventeRien()
    {
        var suivi = new SuiviParcours
        {
            Debut = DateTime.Now.AddHours(-2), Probleme = "Lent <script>alert(1)</script>", Resultat = Resultat.Partiel, Remarques = "Prévoir un SSD & plus de mémoire", Intervenant = "Yokas",
            Avant = new() { Processus = 214 }, Apres = new() { Processus = 158 },
            Actions = { "Mise à jour installée : KB5072033", Reinstallation.Note("VLC") }, AReinstaller = { new() { Nom = "Compta" } },
        };
        Changement C(string description, string type = "", int heures = -1, bool annule = false) => new() { Description = description, Type = type, Date = DateTime.Now.AddHours(heures), Annule = annule };
        var historique = new[]
        {
            C("Logiciel retiré : Avast", Historique.TypeLogicielRetire), C("Logiciel retiré : VLC", Historique.TypeLogicielRetire),
            C("Publicités désactivées"), C("Publicités désactivées"), C("Réglage annulé", annule: true), C("Ancienne intervention", heures: -30),
        };
        var contenu = Bilan.Rassembler(suivi, historique, new ResultatDiagnostic[] { new(Niveau.Ok, "Bon", ""), new(Niveau.Attention, "Disque presque plein", ""), new(Niveau.Probleme, "Pare-feu inactif", "") });
        Assert.Equal(new[] { "Avast" }, contenu.Retires);   // VLC a été réinstallé
        Assert.Equal(new[] { "Publicités désactivées" }, contenu.Reglages);
        Assert.Equal(new[] { "Pare-feu inactif", "Disque presque plein", "Logiciel à réinstaller : Compta" }, contenu.ASurveiller);

        var html = Bilan.EnHtml(contenu);
        Assert.DoesNotContain("<script", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("SSD &amp; plus", html);
        Assert.All(new[] { "Problème partiellement résolu", "KB5072033", "214", "158", "par Yokas" }, t => Assert.Contains(t, System.Net.WebUtility.HtmlDecode(html)));
        if (Environment.GetEnvironmentVariable("DPC_CAPTURES") == "true") _sortie.WriteLine("BILANHTML " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(html)));
    }

    [Fact]
    public void UneVerificationManqueeEstDite()
    {
        var html = System.Net.WebUtility.HtmlDecode(Bilan.EnHtml(Bilan.Rassembler(new SuiviParcours(), Array.Empty<Changement>(), null)));
        Assert.Contains("n'a pas pu", html);
        Assert.Contains("Résultat non vérifié", html);
        Assert.DoesNotContain("Actions effectuées", html);
    }
}
