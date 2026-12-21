using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace DepannagePC.Tests;

/// <summary>Le catalogue de débloat respecte les promesses faites à l'utilisateur.</summary>
public class CatalogueTests
{
    private static readonly string[] Profils = { "Minimum", "Recommande", "Agressif", "Total", "" };
    private static readonly string[] Types = { "DWord", "QWord", "String", "ExpandString", "Binary" };
    private static IEnumerable<(Reglage r, OperationRegistre op)> Operations() =>
        Debloat.ReglagesDuCatalogue.SelectMany(r => r.Operations.Select(op => (r, op)));

    [Fact]
    public void IdentifiantsUniques()
    {
        Assert.Equal(Debloat.ReglagesDuCatalogue.Count, Debloat.ReglagesDuCatalogue.Select(r => r.Id).Distinct().Count());
        Assert.Equal(Debloat.ApplisDuCatalogue.Count, Debloat.ApplisDuCatalogue.Select(a => a.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void ProfilsEtRisquesConnus()
    {
        foreach (var r in Debloat.ReglagesDuCatalogue)
        {
            Assert.Contains(r.Profil, Profils);
            Assert.Contains(r.Risque, new[] { "Faible", "Moyen", "Élevé" });
            Assert.False(string.IsNullOrWhiteSpace(r.CeQueCaFait), r.Id);
            Assert.False(string.IsNullOrWhiteSpace(r.CeQueCaChange), r.Id);
            Assert.NotEmpty(r.Operations);
        }
        foreach (var a in Debloat.ApplisDuCatalogue) Assert.Contains(a.Profil, Profils);
    }

    [Fact]
    public void ProfilsCourantsSansRisque()
    {
        foreach (var r in Debloat.ReglagesDuCatalogue.Where(r => r.Profil is "Minimum" or "Recommande"))
            Assert.True(r.Risque == "Faible", $"{r.Id} est classé {r.Profil} avec un risque {r.Risque}");
    }

    [Fact]
    public void ToutesLesValeursSontConvertibles()
    {
        foreach (var (r, op) in Operations())
        {
            Assert.True(Enum.TryParse<RegistryHive>(op.Ruche, out _), $"{r.Id} : ruche {op.Ruche}");
            Assert.Contains(op.Action, new[] { "Ecrire", "Supprimer", "Bits" });
            if (op.Action == "Supprimer") continue;
            Assert.Contains(op.Type, Types);
            if (op.Action == "Bits")
            {
                Assert.Equal("Binary", op.Type);
                Assert.Equal(Convert.FromHexString(op.Masque!).Length, Convert.FromHexString(op.Valeur!).Length);
                continue;
            }
            var ex = Record.Exception(() => Debloat.Convertir(op));
            Assert.True(ex is null, $"{r.Id} : {op.Nom} = {op.Valeur} ({op.Type})");
        }
    }

    [Fact]
    public void DefenderJamaisTouche()
    {
        foreach (var (r, op) in Operations())
            foreach (var interdit in new[] { "Defender", "Spynet", "SmartScreen", "WinDefend", "SecurityHealth" })
                Assert.DoesNotContain(interdit, op.Cle, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnServiceAbsentNestJamaisCree()
    {
        foreach (var (r, op) in Operations().Where(x => x.op.Cle.StartsWith(@"SYSTEM\CurrentControlSet\Services\", StringComparison.OrdinalIgnoreCase)))
            Assert.True(op.SiCleExiste, $"{r.Id} : {op.Cle}");
    }

    [Fact]
    public void AucuneValeurContradictoire()
    {
        var ecritures = Operations().Where(x => x.op.Action == "Ecrire")
            .GroupBy(x => (x.op.Ruche, Cle: x.op.Cle.ToLowerInvariant(), Nom: x.op.Nom.ToLowerInvariant()));
        foreach (var g in ecritures)
            Assert.True(g.Select(x => x.op.Valeur).Distinct().Count() == 1, $"Valeurs différentes pour {g.Key.Cle}\\{g.Key.Nom}");
    }

    [Fact]
    public void ToutesLesOperationsSontAutoriseesALAnnulation()
    {
        foreach (var (r, op) in Operations())
            Assert.True(Debloat.EstOperationConnue(Enum.Parse<RegistryHive>(op.Ruche), op.Cle, op.Nom), r.Id);
        Assert.False(Debloat.EstOperationConnue(RegistryHive.LocalMachine,
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Malveillant"));
    }

    /// <summary>Applis dont un joueur, un travailleur ou Windows lui-même a besoin : jamais dans un profil courant.</summary>
    [Theory]
    [InlineData("Microsoft.GamingApp")]
    [InlineData("Microsoft.XboxGamingOverlay")]
    [InlineData("Microsoft.XboxGameOverlay")]
    [InlineData("Microsoft.XboxIdentityProvider")]
    [InlineData("Microsoft.WindowsStore")]
    [InlineData("Microsoft.Windows.Photos")]
    [InlineData("Microsoft.DesktopAppInstaller")]
    [InlineData("Microsoft.OutlookForWindows")]
    [InlineData("Microsoft.YourPhone")]
    [InlineData("Microsoft.ZuneVideo")]
    public void AppliIndispensableHorsProfilsCourants(string id)
    {
        var a = Debloat.ApplisDuCatalogue.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (a is not null) Assert.Contains(a.Profil, new[] { "Total", "" });
    }

    [Fact]
    public void BitsNeChangentQueLeMasque()
    {
        var op = new OperationRegistre { Action = "Bits", Type = "Binary", Masque = "0E00", Valeur = "0000" };
        Assert.Equal(new byte[] { 0x90, 0xFF }, Debloat.AppliquerBits(new byte[] { 0x9E, 0xFF }, op));
    }
}
