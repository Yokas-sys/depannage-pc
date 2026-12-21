using System.IO;
using DepannagePC.Services;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

/// <summary>Le diagnostic complet, tel que l'utilisateur le voit, sur le Windows qui lance les tests.</summary>
[Collection("Historique")]
public class DiagnosticCompletTests(ITestOutputHelper sortie)
{
    [Fact]
    public async Task DiagnosticComplet()
    {
        Historique.Dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));
        Historique.ProtegerDossier = false;
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var resultats = await Diagnostic.LancerAsync();
        sortie.WriteLine($"Durée : {chrono.Elapsed.TotalSeconds:0} s");
        foreach (var r in resultats) sortie.WriteLine($"[{r.Etiquette}] {r.Titre} | {r.Detail} | bouton : {r.Action ?? "aucun"}");
        Assert.True(resultats.Count >= 8);
        // Un bouton doit toujours mener quelque part.
        Assert.All(resultats.Where(r => r.Action is not null), r => Assert.True(r.Page is not null || r.Lien is not null || r.Corriger is not null));
    }
}
