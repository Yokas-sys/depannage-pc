using System.IO;
using DepannagePC.Pages;
using DepannagePC.Services;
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
}
