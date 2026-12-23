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
        Assert.True(lus[1].IdTronque);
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
        var bonne = new LigneMiseAJour("A", "", _ => Task.FromResult(true));
        var ratee = new LigneMiseAJour("B", "", _ => throw new InvalidOperationException("raison"));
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
        Assert.Equal((majeure, !majeure), (p.VersionMajeure, LigneMiseAJour.De(p).Selectionne));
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
        var lignes = new List<LigneMiseAJour>();
        if (logiciel is not null) lignes.Add(LigneMiseAJour.De(logiciel));
        if (petite is not null) lignes.Add(LigneMiseAJour.De(petite));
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
        const string service = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\wuauserv", strategie = @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
        _sortie.WriteLine("Blocages d'origine : " + string.Join(", ", ReparationWindowsUpdate.ListerBlocages()));
        await ExecuteurCommande.ExecuterAsync("sc.exe", "config wuauserv start= disabled", ExecuteurCommande.EncodageOem, _ => { }, default);
        await ExecuteurCommande.ExecuterAsync("net.exe", "stop wuauserv /y", ExecuteurCommande.EncodageOem, _ => { }, default);
        Registry.SetValue(strategie, "NoAutoUpdate", 1);
        try
        {
            Assert.True(ReparationWindowsUpdate.ListerBlocages().Count >= 2);
            var refus = await Record.ExceptionAsync(MisesAJourWindows.ChercherAsync);
            _sortie.WriteLine("Recherche avant réparation : " + refus?.Message);
            _sortie.WriteLine("REPARATION " + await ReparationWindowsUpdate.ReparerAsync(l => _sortie.WriteLine("  " + l)));
            Assert.Empty(ReparationWindowsUpdate.ListerBlocages());
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            Assert.Empty(Directory.GetDirectories(Path.Combine(windows, "SoftwareDistribution"), "*.dpc-ancien"));
            _sortie.WriteLine("catroot2 écarté restant : " + Directory.Exists(Path.Combine(windows, "System32", "catroot2.dpc-ancien")));

            Assert.Empty((await Historique.AnnulerToutAsync()).Erreurs);
            Assert.Equal((4, 1), ((int)Registry.GetValue(service, "Start", 0)!, (int)Registry.GetValue(strategie, "NoAutoUpdate", 0)!));
        }
        finally
        {
            using var au = Registry.LocalMachine.OpenSubKey(strategie[19..], writable: true);
            au?.DeleteValue("NoAutoUpdate", throwOnMissingValue: false);
            await ExecuteurCommande.ExecuterAsync("sc.exe", "config wuauserv start= demand", ExecuteurCommande.EncodageOem, _ => { }, default);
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
}
