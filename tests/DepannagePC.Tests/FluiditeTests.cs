using System.Diagnostics;
using System.IO;
using DepannagePC.Pages;
using DepannagePC.Services;
using Xunit;

namespace DepannagePC.Tests;

[Collection("Historique")]
public class FluiditeTests
{
    [Fact]
    public async Task UneVerificationBloqueeNArretePasLeDiagnostic()
    {
        var chrono = Stopwatch.StartNew();
        var r = await Diagnostic.ExecuterAsync("test", async () => { await Task.Delay(Timeout.Infinite); return new(); }, TimeSpan.FromMilliseconds(200));
        Assert.Null(r);
        Assert.True(chrono.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task UneVerificationBloqueeDeFaconSynchroneNArretePasLeDiagnostic()
    {
        using var fin = new ManualResetEventSlim();
        var r = await Diagnostic.ExecuterAsync("test", () => { fin.Wait(); return Task.FromResult(new List<ResultatDiagnostic>()); }, TimeSpan.FromMilliseconds(200));
        fin.Set();
        Assert.Null(r);
    }

    [Fact]
    public async Task UneVerificationEnErreurEstSignalee() =>
        Assert.Null(await Diagnostic.ExecuterAsync("test", () => throw new InvalidOperationException("panne"), TimeSpan.FromSeconds(5)));

    [Fact]
    public void UneCaseNEstRedessineeQueSiSaValeurChange()
    {
        var ligne = new LigneCapteur { Id = "1", Composant = "c", Nom = "n", Type = "t", Valeur = "45 °C" };
        var changements = 0;
        ligne.PropertyChanged += (_, _) => changements++;
        ligne.Valeur = "45 °C";
        Assert.Equal(0, changements);
        ligne.Valeur = "46 °C";
        Assert.Equal(1, changements);
    }

    [Fact]
    public void CocherUnReglagePrevientLEcran()
    {
        var reglage = new Reglage();
        var noms = new List<string?>();
        reglage.PropertyChanged += (_, e) => noms.Add(e.PropertyName);
        reglage.Selectionne = true;
        reglage.Selectionne = true;
        Assert.Equal(new[] { "Selectionne" }, noms);
    }

    [Fact]
    public async Task ChangementsSimultanesTousEnregistres()
    {
        var (dossier, protege) = (Historique.Dossier, Historique.ProtegerDossier);
        Historique.Dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));
        Historique.ProtegerDossier = false;
        try
        {
            await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() =>
                Historique.Ajouter(new Changement { Module = "Test", Description = $"{i}" }))));
            Assert.Equal(20, Historique.Lire().Count);
        }
        finally { (Historique.Dossier, Historique.ProtegerDossier) = (dossier, protege); }
    }
}
