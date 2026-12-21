using System.IO;
using System.Text.Json;
using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;

namespace DepannagePC.Tests;

/// <summary>
/// Aller-retour sur le vrai registre, dans une clé de test de l'utilisateur courant, avec un
/// historique dans un dossier temporaire. Vérifie que l'annulation remet tout à l'identique.
/// </summary>
[Collection("Historique")]
public sealed class HistoriqueTests : IDisposable
{
    private const string Racine = @"Software\DepannagePC.Tests";
    private readonly string _cle = Racine + @"\" + Guid.NewGuid().ToString("N");
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    public HistoriqueTests()
    {
        Historique.Dossier = _dossier;
        Historique.ProtegerDossier = false;
        Historique.OperationAutorisee = (_, cle, _) => cle.Contains("DepannagePC.Tests", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(Racine, throwOnMissingSubKey: false);
        try { Directory.Delete(_dossier, recursive: true); } catch { }
    }

    private static RegistryKey? Ouvrir(string cle) => Registry.CurrentUser.OpenSubKey(cle);
    private Changement Dernier() => Historique.Lire().Last();

    [Fact]
    public async Task LesClesCreeesDisparaissentALAnnulation()
    {
        var profonde = _cle + @"\Sous\InprocServer32";
        Historique.ModifierValeurRegistre("Test", "Création", RegistryHive.CurrentUser, profonde, "", "", RegistryValueKind.String);
        using (var k = Ouvrir(profonde)) Assert.NotNull(k);

        await Historique.AnnulerAsync(Dernier().Id);

        using (var k = Ouvrir(_cle)) Assert.Null(k);
    }

    [Fact]
    public async Task LAncienneValeurRevientAvecSonType()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(_cle))
            k.SetValue("Chemin", "%SystemRoot%\\a", RegistryValueKind.ExpandString);

        Historique.ModifierValeurRegistre("Test", "Changement", RegistryHive.CurrentUser, _cle, "Chemin", 5, RegistryValueKind.DWord);
        await Historique.AnnulerAsync(Dernier().Id);

        using var lecture = Ouvrir(_cle)!;
        Assert.Equal(RegistryValueKind.ExpandString, lecture.GetValueKind("Chemin"));
        Assert.Equal("%SystemRoot%\\a", lecture.GetValue("Chemin", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
    }

    [Fact]
    public async Task UneValeurModifieeDepuisNestPasEcraseeSansAccord()
    {
        Historique.ModifierValeurRegistre("Test", "Changement", RegistryHive.CurrentUser, _cle, "V", 1, RegistryValueKind.DWord);
        using (var k = Registry.CurrentUser.CreateSubKey(_cle)) k.SetValue("V", 2, RegistryValueKind.DWord);
        var id = Dernier().Id;

        await Assert.ThrowsAsync<ConflitAnnulationException>(() => Historique.AnnulerAsync(id));
        using (var k = Ouvrir(_cle)!) Assert.Equal(2, k.GetValue("V"));

        await Historique.AnnulerAsync(id, forcer: true);
        using (var k = Ouvrir(_cle)) Assert.Null(k?.GetValue("V"));
    }

    [Fact]
    public void UnHistoriqueAbimeNestJamaisEcrase()
    {
        Directory.CreateDirectory(_dossier);
        var fichier = Path.Combine(_dossier, "historique.json");
        File.WriteAllText(fichier, "{ pas du json");

        Assert.Throws<HistoriqueIndisponibleException>(() =>
            Historique.ModifierValeurRegistre("Test", "Changement", RegistryHive.CurrentUser, _cle, "V", 1, RegistryValueKind.DWord));

        Assert.Equal("{ pas du json", File.ReadAllText(fichier));
        using (var k = Ouvrir(_cle)) Assert.Null(k);
        Assert.NotEmpty(Directory.GetFiles(_dossier, "historique.corrompu-*.json"));
        Assert.NotNull(Historique.Probleme);
    }

    [Fact]
    public async Task UneOperationHorsListeBlancheEstRefusee()
    {
        Historique.ModifierValeurRegistre("Test", "Changement", RegistryHive.CurrentUser, _cle, "V", 1, RegistryValueKind.DWord);
        Historique.OperationAutorisee = (_, _, _) => false;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Historique.AnnulerAsync(Dernier().Id));
        using (var k = Ouvrir(_cle)!) Assert.Equal(1, k.GetValue("V"));
    }

    [Fact]
    public async Task UneErreurNArretePasLAnnulationDuGroupe()
    {
        Historique.ModifierValeurRegistre("Test", "Bonne étape", RegistryHive.CurrentUser, _cle, "V", 1, RegistryValueKind.DWord, "groupe");
        var bonne = Dernier();
        // Étape plus récente du même groupe, qui échouera (ruche inconnue).
        var liste = Historique.Lire();
        liste.Add(new Changement
        {
            Module = "Test", Description = "Mauvaise étape", Type = Historique.TypeValeurRegistre, Groupe = "groupe",
            Donnees = { ["ruche"] = "Inconnue", ["cle"] = _cle, ["nom"] = "X", ["ancienType"] = null },
        });
        File.WriteAllText(Path.Combine(_dossier, "historique.json"), JsonSerializer.Serialize(liste));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Historique.AnnulerGroupeAsync(bonne.Id));

        Assert.True(Historique.Lire().Single(c => c.Id == bonne.Id).Annule);
        using (var k = Ouvrir(_cle)) Assert.Null(k);
    }

    [Fact]
    public async Task ToutAnnulerVaDuPlusRecentAuPlusAncien()
    {
        Historique.ModifierValeurRegistre("Test", "1", RegistryHive.CurrentUser, _cle, "V", 1, RegistryValueKind.DWord);
        Historique.ModifierValeurRegistre("Test", "2", RegistryHive.CurrentUser, _cle, "V", 2, RegistryValueKind.DWord);

        var resultat = await Historique.AnnulerToutAsync();

        Assert.Empty(resultat.Erreurs);
        Assert.Empty(resultat.Conflits);
        using (var k = Ouvrir(_cle)) Assert.Null(k);
    }
}
