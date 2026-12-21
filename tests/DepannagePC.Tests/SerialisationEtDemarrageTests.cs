using DepannagePC.Services;
using Microsoft.Win32;
using Xunit;

namespace DepannagePC.Tests;

public class SerialisationTests
{
    public static IEnumerable<object[]> Valeurs() => new[]
    {
        new object[] { -1, RegistryValueKind.DWord },
        new object[] { 0, RegistryValueKind.DWord },
        new object[] { long.MaxValue, RegistryValueKind.QWord },
        new object[] { "texte", RegistryValueKind.String },
        new object[] { "", RegistryValueKind.String },
        new object[] { "%SystemRoot%\\x", RegistryValueKind.ExpandString },
        new object[] { new[] { "a", "b" }, RegistryValueKind.MultiString },
        new object[] { Array.Empty<string>(), RegistryValueKind.MultiString },
        new object[] { new byte[] { 1, 2, 255 }, RegistryValueKind.Binary },
        new object[] { Array.Empty<byte>(), RegistryValueKind.Binary },
        new object[] { new byte[] { 7 }, RegistryValueKind.None },
    };

    [Theory]
    [MemberData(nameof(Valeurs))]
    public void AllerRetour(object valeur, RegistryValueKind type)
    {
        var texte = Historique.Serialiser(valeur, type);
        Assert.Equal(valeur, Historique.Deserialiser(texte, type));
    }
}

public class DemarrageTests
{
    [Theory]
    [InlineData("SecurityHealth", @"C:\Windows\system32\SecurityHealthSystray.exe", Classement.Protege)]
    [InlineData("RtkAudUService", @"C:\Windows\System32\RtkAudUService64.exe", Classement.Protege)]
    [InlineData("Steam", @"C:\Program Files (x86)\Steam\steam.exe -silent", Classement.Recommande)]
    [InlineData("Discord", @"C:\Users\x\AppData\Local\Discord\Update.exe", Classement.Recommande)]
    [InlineData("OneDrive", @"C:\Program Files\Microsoft OneDrive\OneDrive.exe /background", Classement.Prudence)]
    [InlineData("ms-teams", @"C:\Program Files\WindowsApps\MSTeams\ms-teams.exe", Classement.Prudence)]
    [InlineData("PresetLoader", @"C:\Outils\preset.exe", Classement.Facultatif)]
    [InlineData("OfficeReset", @"C:\Outils\reset.exe", Classement.Facultatif)]
    public void Classement_(string nom, string commande, Classement attendu) =>
        Assert.Equal(attendu, Demarrage.Classer(nom, commande));

    [Fact]
    public void SeulesLesClesStartupApprovedSontModifiables()
    {
        Assert.True(Demarrage.EstCleApprouve(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"));
        Assert.False(Demarrage.EstCleApprouve(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"));
    }
}
