using System.IO;
using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

[Collection("Historique")]
public sealed class RegistreTests : IDisposable
{
    private const string Courante = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";
    private readonly ITestOutputHelper _sortie;
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    public RegistreTests(ITestOutputHelper sortie)
    {
        _sortie = sortie;
        Historique.Dossier = _dossier;
        Historique.ProtegerDossier = false;
        Historique.RetablirListeBlanche();
    }

    public void Dispose() { try { Directory.Delete(_dossier, recursive: true); } catch { } }

    [Theory]
    [InlineData("\"C:\\Program Files\\Jeu\\unins000.exe\" /SILENT", @"C:\Program Files\Jeu\unins000.exe")]
    [InlineData(@"C:\Program Files\Jeu\unins000.exe /S", @"C:\Program Files\Jeu\unins000.exe")]
    [InlineData("MsiExec.exe /X{0000}", null)]
    [InlineData("rundll32.exe C:\\a.dll,Fin", null)]
    [InlineData(@"\\serveur\partage\a.exe", null)]
    [InlineData(@"%INCONNUE%\a.exe", null)]
    [InlineData("\"C:\\sans fin", null)]
    [InlineData(null, null)]
    public void LeProgrammeEstLuOuIgnore(string? commande, string? attendu) => Assert.Equal(attendu, RestesRegistre.Programme(commande));

    [Theory]
    [InlineData(false, "", false, true)]
    [InlineData(true, "", false, false)]            // géré par Windows Installer
    [InlineData(false, @"C:\Jeu", true, false)]     // le dossier du logiciel est encore là
    [InlineData(false, @"C:\Jeu", false, true)]
    public void LeDouteConserveLEntree(bool msi, string dossier, bool dossierPresent, bool reste)
    {
        var valeurs = new Dictionary<string, string?> { ["DisplayName"] = "Jeu", ["UninstallString"] = @"C:\Jeu\u.exe", ["InstallLocation"] = dossier };
        Assert.Equal(reste, RestesRegistre.DesinstalleurAbsent(valeurs.GetValueOrDefault, msi, _ => true, _ => dossierPresent) is not null);
        Assert.Null(RestesRegistre.DesinstalleurAbsent(valeurs.GetValueOrDefault, msi, _ => false, _ => dossierPresent));
        valeurs["DisplayIcon"] = @"C:\Autre\jeu.exe,0";   // le programme principal existe encore ailleurs
        Assert.Null(RestesRegistre.DesinstalleurAbsent(valeurs.GetValueOrDefault, msi, f => f == @"C:\Jeu\u.exe", _ => dossierPresent));
    }

    [Theory]
    [InlineData(RegistryHive.LocalMachine, Courante + @"Uninstall\Jeu", null, true)]
    [InlineData(RegistryHive.LocalMachine, Courante + "Uninstall", null, false)]
    [InlineData(RegistryHive.LocalMachine, Courante + @"Uninstall\", null, false)]
    [InlineData(RegistryHive.LocalMachine, Courante + @"Uninstall\Jeu\Sous", null, false)]
    [InlineData(RegistryHive.LocalMachine, Courante + "Uninstall\\Jeu\" /f", null, false)]
    [InlineData(RegistryHive.LocalMachine, Courante + "Run", "Jeu", true)]
    [InlineData(RegistryHive.LocalMachine, Courante + "RunOnce", "Jeu", false)]
    [InlineData(RegistryHive.LocalMachine, Courante + "Policies", "Jeu", false)]
    [InlineData(RegistryHive.Users, @"S-1-5-21-1\" + Courante + "Run", "Jeu", true)]
    [InlineData(RegistryHive.CurrentUser, Courante + "Run", "Jeu", false)]
    public void SeulsLesEmplacementsPrevusSontModifiables(RegistryHive ruche, string cle, string? valeur, bool attendu) =>
        Assert.Equal(attendu, RestesRegistre.EstReste(ruche, cle, valeur));

    /// <summary>Crée de faux restes, les retire, puis vérifie qu'ils reviennent à l'identique.</summary>
    [FactMachineJetable]
    public async Task RestesReelsRetiresPuisRendus()
    {
        const string absent = @"C:\Program Files\DepannagePC.Tests\absent.exe";
        const string desinstallation = @"HKEY_LOCAL_MACHINE\" + Courante + @"Uninstall\DepannagePC.Tests", raccourci = @"HKEY_CURRENT_USER\" + Courante + @"App Paths\DepannagePC.Tests.exe",
            demarrage = @"HKEY_CURRENT_USER\" + Courante + "Run";
        var dejaLa = RestesRegistre.Chercher();
        foreach (var r in dejaLa) _sortie.WriteLine($"RESTE {r.Nom} | {r.Categorie} | {r.FichierAbsent} | {r.Emplacement}");
        try
        {
            Registry.SetValue(desinstallation, "DisplayName", "Jeu été");
            Registry.SetValue(desinstallation, "UninstallString", $"\"{absent}\" /S");
            Registry.SetValue(desinstallation, "Taille", 42);
            Registry.SetValue(raccourci, "", absent);
            Registry.SetValue(demarrage, "DepannagePC.Tests", $"\"{absent}\" --demarrage", RegistryValueKind.ExpandString);

            var trouves = RestesRegistre.Chercher().Where(r => r.FichierAbsent == absent).ToList();
            Assert.Equal(3, trouves.Count);
            foreach (var r in trouves) await RestesRegistre.RetirerAsync(r, "groupe");
            Assert.Equal(dejaLa.Count, RestesRegistre.Chercher().Count);

            var fin = await Historique.AnnulerToutAsync();
            Assert.Empty(fin.Erreurs);
            Assert.Empty(fin.Conflits);
            Assert.Equal(("Jeu été", 42, absent), (Registry.GetValue(desinstallation, "DisplayName", null), Registry.GetValue(desinstallation, "Taille", null), Registry.GetValue(raccourci, "", null)));
            using var run = Registry.CurrentUser.OpenSubKey(Courante + "Run")!;
            Assert.Equal(RegistryValueKind.ExpandString, run.GetValueKind("DepannagePC.Tests"));
        }
        finally
        {
            Registry.LocalMachine.DeleteSubKeyTree(Courante + @"Uninstall\DepannagePC.Tests", false);
            Registry.CurrentUser.DeleteSubKeyTree(Courante + @"App Paths\DepannagePC.Tests.exe", false);
            using var run = Registry.CurrentUser.OpenSubKey(Courante + "Run", writable: true);
            run?.DeleteValue("DepannagePC.Tests", false);
        }
    }
}
