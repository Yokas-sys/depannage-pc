using System.Diagnostics;
using System.IO;
using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;

namespace DepannagePC.Tests;

/// <summary>Modifie de vrais réglages de Windows : ne tourne que sur la machine jetable de GitHub Actions.</summary>
public sealed class FactMachineJetable : FactAttribute
{
    public FactMachineJetable()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            Skip = "Modifie des réglages système : réservé à la machine jetable de GitHub Actions.";
    }
}

/// <summary>Pour chaque mauvais réglage : le poser, le détecter, le corriger, annuler, vérifier qu'il est revenu.</summary>
[Collection("Historique")]
public sealed class CorrectionsTests : IDisposable
{
    private const string Maintenance = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance";
    private const string Fichiers = @"SYSTEM\CurrentControlSet\Control\FileSystem";
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    public CorrectionsTests()
    {
        Historique.Dossier = _dossier;
        Historique.ProtegerDossier = false;
        Historique.OperationAutorisee = ReglagesSuspects.EstOperationConnue;
    }

    public void Dispose() { try { Directory.Delete(_dossier, recursive: true); } catch { } }

    private static void Commande(string programme, string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo(programme, arguments) { UseShellExecute = false })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    private static async Task<ResultatDiagnostic?> Chercher(string extrait) =>
        (await ReglagesSuspects.DiagnostiquerAsync()).SingleOrDefault(r => r.Titre.Contains(extrait));

    private static async Task AllerRetour(string extrait)
    {
        var trouve = await Chercher(extrait);
        Assert.NotNull(trouve);
        Assert.NotNull(trouve.Confirmation);
        await trouve.Corriger!();
        Assert.Null(await Chercher(extrait));

        var annulation = await Historique.AnnulerToutAsync();
        Assert.Empty(annulation.Erreurs);
        Assert.Empty(annulation.Conflits);
        Assert.NotNull(await Chercher(extrait));
    }

    [FactMachineJetable]
    public async Task Horloge()
    {
        foreach (var option in ReglagesSuspects.OptionsHorloge) Commande("bcdedit.exe", $"/set {{current}} {option} yes");
        await AllerRetour("Horloge");
        foreach (var option in ReglagesSuspects.OptionsHorloge) Commande("bcdedit.exe", $"/deletevalue {{current}} {option}");
    }

    [FactMachineJetable]
    public async Task EntretienAutomatique()
    {
        using var k = Registry.LocalMachine.CreateSubKey(Maintenance);
        k.SetValue("MaintenanceDisabled", 1, RegistryValueKind.DWord);
        await AllerRetour("Entretien automatique");
        k.DeleteValue("MaintenanceDisabled");
    }

    [FactMachineJetable]
    public async Task Trim()
    {
        // Posé avec l'outil officiel, pour vérifier que l'appli lit bien la valeur que Windows utilise.
        Commande("fsutil.exe", "behavior set DisableDeleteNotify NTFS 1");
        await AllerRetour("TRIM");
        Commande("fsutil.exe", "behavior set DisableDeleteNotify NTFS 0");
        Assert.Null(await Chercher("TRIM"));
    }

    [FactMachineJetable]
    public async Task ModeDAlimentation()
    {
        Commande("powercfg.exe", "/setactive a1841308-3541-4fab-bc81-f71556f20b4a");
        await AllerRetour("économie d'énergie");
        Commande("powercfg.exe", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e");
    }
}
