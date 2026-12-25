using System.Buffers.Binary;
using System.Text;
using DepannagePC.Services;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

public class ArretsTests(ITestOutputHelper sortie)
{
    private static readonly DateTime Soir = new(2026, 12, 24, 21, 40, 0);
    private static readonly PiloteFichier Nvidia = new("nvlddmkm.sys", "NVIDIA Windows Kernel Mode Driver", "NVIDIA Corporation", "32.0.15.8142", new(2026, 3, 4), false);

    /// <summary>Un PC aux écrans noirs, tel que l'écran l'affiche ; sert aussi aux captures.</summary>
    internal static List<Arret> Exemple() =>
    [
        new()
        {
            Cause = CauseArret.Bouton, Date = Soir.AddMinutes(4), Coupure = Soir,
            Evenements = [new(Soir.AddMinutes(-1), "Display", 4101, "Le pilote d'affichage nvlddmkm ne répondait plus et a été récupéré.", GenreEvenement.Affichage),
                          new(Soir.AddSeconds(-20), "Service Control Manager", 7031, "Le service Exemple s'est arrêté de manière inattendue.")],
        },
        new()
        {
            Cause = CauseArret.EcranBleu, Date = Soir.AddDays(-2), Coupure = Soir.AddDays(-2).AddMinutes(-2), Code = 0x116, Designe = Nvidia,
            Vidage = new() { Fichier = @"C:\Windows\Minidump\122226-9171-01.dmp", Code = 0x116, Date = Soir.AddDays(-2).AddMinutes(-2), Parametres = [0xFFFFB18F633DF4A0, 0xFFFFF8064BB2B8E4, 0, 0x2470], Allume = TimeSpan.FromMinutes(134) },
        },
        new() { Cause = CauseArret.Affichage, Date = Soir.AddDays(-3), Code = 0x141, Repetitions = 2, Evenements = [new(Soir.AddDays(-3), "Rapport de Windows", 1001, "Incident 0x141 : la carte graphique a cessé de répondre.", GenreEvenement.Affichage)] },
        new() { Cause = CauseArret.SansTrace, Date = Soir.AddDays(-9), Coupure = Soir.AddDays(-9).AddMinutes(-31) },
    ];

    // ---------- Événement 41 ----------

    private static string Evenement41(string code = "0", string bouton = "0", string veille = "0", string longAppui = "false") =>
        "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><EventData>" +
        $"<Data Name='BugcheckCode'>{code}</Data><Data Name='BugcheckParameter1'>0x0</Data><Data Name='SleepInProgress'>{veille}</Data>" +
        $"<Data Name='PowerButtonTimestamp'>{bouton}</Data><Data Name='LongPowerButtonPressDetected'>{longAppui}</Data></EventData></Event>";

    [Theory]
    [InlineData("159", "0", "0", "false", CauseArret.EcranBleu)]
    [InlineData("0", "131728546170882432", "0", "false", CauseArret.Bouton)]
    [InlineData("0", "0", "0", "true", CauseArret.Bouton)]
    [InlineData("0", "0", "4", "false", CauseArret.Veille)]
    [InlineData("0", "0", "false", "false", CauseArret.SansTrace)]
    [InlineData("278", "131728546170882432", "0", "true", CauseArret.EcranBleu)]
    public void LEvenement41DonneLaCause(string code, string bouton, string veille, string longAppui, CauseArret attendue)
    {
        var r = LectureArrets.Interpreter41(Soir, Evenement41(code, bouton, veille, longAppui), null);
        Assert.Equal(attendue, Arrets.Classer(r.Code, r.Bouton, r.Veille));
    }

    [Fact]
    public void LeDernierSigneDeVieEstLuDansLesDonneesEtNonDansLeTexte()
    {
        var octets = new ushort[] { 2026, 12, 4, 24, 21, 40, 5, 0 }.SelectMany(BitConverter.GetBytes).ToArray();
        Assert.Equal(Soir.AddSeconds(5), LectureArrets.LireSigneDeVie(octets, Soir.AddMinutes(4)));
        Assert.Null(LectureArrets.LireSigneDeVie(octets, Soir.AddDays(-1)));      // postérieur au redémarrage
        Assert.Null(LectureArrets.LireSigneDeVie(new byte[32], Soir));
        Assert.Null(LectureArrets.LireSigneDeVie([1, 2], Soir));
    }

    // ---------- Rapprochement ----------

    private static VidagePlantage Vidage(DateTime date, uint code) => new() { Fichier = "a.dmp", Date = date, Code = code };

    [Fact]
    public void LesTroisTracesDUnMemePlantageNeFontQuUnArret()
    {
        var arret = Assert.Single(LectureArrets.Rapprocher(
            [new(Soir.AddMinutes(2), 0x7E, false, false, Soir)], [(Soir.AddMinutes(3), 0x1000007Eu)],
            [Vidage(Soir, 0x1000007E), Vidage(Soir, 0x7E)], null));
        Assert.Equal(CauseArret.EcranBleu, arret.Cause);
        Assert.NotNull(arret.Vidage);
    }

    [Fact]
    public void UnArretSansCodeEstExpliqueParSonFichier()
    {
        // Windows note parfois « 0 » dans l'événement 41 alors qu'un fichier de plantage existe.
        var arrets = LectureArrets.Rapprocher([new(Soir.AddMinutes(2), 0, true, false, Soir), new(Soir.AddDays(3), 0, false, false, Soir.AddDays(3).AddMinutes(-1))], [], [Vidage(Soir.AddSeconds(20), 0x116)], null);
        Assert.Equal([CauseArret.EcranBleu, CauseArret.SansTrace], arrets.Select(a => a.Cause));
    }

    [Fact]
    public void UnFichierSansEvenementResteVisible() =>
        Assert.Equal(0x124u, Assert.Single(LectureArrets.Rapprocher([], [], [Vidage(Soir, 0x124)], null)).Code);

    [Fact]
    public void LesSignalementsProchesSontReunisOuRattachesALArret()
    {
        LectureArrets.Signalement S(DateTime d) => new(d, null, "nvlddmkm", 153, "Erreur " + d.Ticks);
        var (arrets, isoles) = LectureArrets.Rattacher([S(Soir.AddMinutes(-2)), S(Soir.AddDays(-1)), S(Soir.AddDays(-1).AddMinutes(3)), S(Soir.AddDays(-1).AddHours(2))],
            [new() { Cause = CauseArret.Bouton, Date = Soir.AddMinutes(5), Coupure = Soir }]);
        Assert.True(Assert.Single(arrets).EstGraphique);
        Assert.Equal([2, 1], LectureArrets.Regrouper(isoles).Select(a => a.Repetitions));
    }

    // ---------- Conclusions ----------

    [Fact]
    public void DesEcransNoirsOriententDAbordVersLaCarteGraphique()
    {
        var pistes = Arrets.Pistes(Exemple());
        Assert.Equal("Carte graphique ou pilote d'affichage", pistes[0].Titre);
        Assert.Contains("3 fois, dont 2 fois lors d'un arrêt", pistes[0].Detail);
        Assert.Contains(pistes, p => p.Titre == "Blocage ou écran noir");
        Assert.DoesNotContain(pistes, p => p.Titre.Contains("nvlddmkm"));   // déjà dit par la première piste
        Assert.Equal("3 arrêts anormaux et un incident d'affichage sur les 30 derniers jours.", Arrets.Resumer(Exemple(), 30));
    }

    [Fact]
    public void UnPiloteTiersDesigneEstNommeAvecSonEditeur()
    {
        var pilote = new PiloteFichier("exemple.sys", "Pilote réseau", "Exemple SA", "1.2", null, false);
        var piste = Assert.Single(Arrets.Pistes([new() { Cause = CauseArret.EcranBleu, Date = Soir, Code = 0xD1, Designe = pilote }]));
        Assert.Equal("Pilote exemple.sys", piste.Titre);
        Assert.Contains("Exemple SA", piste.Detail);
    }

    [Fact]
    public void SansArretAucunePiste()
    {
        Assert.Empty(Arrets.Pistes([]));
        Assert.StartsWith("Aucun arrêt anormal enregistré", Arrets.Resumer([], 30));
        Assert.Contains("trop récent", Arrets.Resumer([], 2));
    }

    [Fact]
    public void LeDiagnosticRepartitLesArretsEtOuvreLEcran()
    {
        Incident A(CauseArret c) => new(GenrePlantage.ArretBrutal, Soir, c.ToString());
        var r = Assert.Single(Plantages.Evaluer([A(CauseArret.Bouton), A(CauseArret.Bouton), A(CauseArret.SansTrace)]));
        Assert.Contains("2 arrêts en maintenant le bouton, une coupure sans aucune trace", r.Detail);
        Assert.Equal("arrets", r.Page);
        Assert.Equal("arrets", Assert.Single(Plantages.Evaluer([new(GenrePlantage.Affichage, Soir), new(GenrePlantage.Affichage, Soir)])).Page);
    }

    [Fact]
    public void LeRapportProtegeLesTextesDesJournaux()
    {
        var arret = new Arret { Cause = CauseArret.SansTrace, Date = Soir, Evenements = [new(Soir, "x", 1, "<script>alert(1)</script>")] };
        Assert.DoesNotContain("<script>", Arrets.EnHtml("PC", Soir, [], [arret], Arrets.Pistes([arret]), 30));
    }

    // ---------- Fichier de plantage ----------

    /// <summary>Fichier réduit fabriqué : deux pilotes et une pile qui passe par le second.</summary>
    private static byte[] Fabriquer(uint code, ulong adresse)
    {
        var d = new byte[0x4000];
        void E(int p, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(p), v);
        void L(int p, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(p), v);
        "PAGEDU64"u8.CopyTo(d);
        E(0x38, code); L(0x48, adresse); E(0xF98, 4);
        L(0xFA8, (ulong)Soir.ToFileTimeUtc()); L(0x1030, (ulong)TimeSpan.FromHours(2).Ticks);
        E(0x2028, 0x3800); E(0x202C, 0x40);        // pile
        E(0x2030, 0x3000); E(0x2034, 2);           // pilotes
        var noms = new[] { @"\SystemRoot\system32\ntoskrnl.exe", @"\SystemRoot\System32\drivers\exemple.sys" };
        for (var i = 0; i < 2; i++)
        {
            var (entree, texte) = (0x3000 + i * 0x90, 0x3400 + i * 0x100);
            E(entree, (uint)texte); L(entree + 0x38, 0xFFFFF80000000000 + (ulong)i * 0x1000000); E(entree + 0x48, 0x10000);
            E(texte, (uint)noms[i].Length); Encoding.Unicode.GetBytes(noms[i]).CopyTo(d, texte + 4);
        }
        L(0x3808, 0xFFFFF80001000010); L(0x3810, 0xFFFFF80000000020);
        return d;
    }

    [Fact]
    public void LeFichierDePlantageNommeLePiloteEnCause()
    {
        var v = VidagePlantage.Interpreter("a.dmp", Fabriquer(0x1000007E, 0xFFFFF80001000100))!;
        Assert.Equal("exemple.sys", v.Designe!.Nom);
        Assert.Equal(["exemple.sys", "ntoskrnl.exe"], v.EnCours.Select(p => p.Nom));
        Assert.Equal(Soir, v.Date);
        Assert.Equal("0x7E", CodesPlantage.Afficher(v.Code));
        Assert.Equal(TimeSpan.FromHours(2), v.Allume);
    }

    [Fact]
    public void UnFichierAbimeNeProvoquePasDErreur()
    {
        var bon = Fabriquer(0x116, 0xFFFFF80001000100);
        var hasard = new Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var d = bon.AsSpan(0, hasard.Next(bon.Length)).ToArray();
            for (var k = 0; k < 30 && d.Length > 0x2100; k++) d[hasard.Next(0x2000, d.Length)] = (byte)hasard.Next(256);
            VidagePlantage.Interpreter("a.dmp", d);
        }
        Assert.Null(VidagePlantage.Interpreter("a.dmp", new byte[0x3000]));
    }

    // ---------- Vrai Windows ----------

    [Fact]
    public void LaLectureFonctionneSurCeWindows()
    {
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var arrets = LectureArrets.Lire();
        sortie.WriteLine($"{arrets.Count} arrêt(s) lus en {chrono.ElapsedMilliseconds} ms");
        foreach (var a in arrets) sortie.WriteLine($"{a.Moment} {Arrets.Titre(a)} {string.Join(" | ", a.Evenements.Select(e => e.Texte))}");
        Assert.True(chrono.Elapsed < TimeSpan.FromSeconds(30));
        // Le noyau existe partout : sa description prouve que les chemins des fichiers de plantage sont bien traduits.
        var noyau = PiloteFichier.Decrire(new(@"\SystemRoot\system32\ntoskrnl.exe", 0, 1));
        sortie.WriteLine(noyau.Affichage);
        Assert.True(noyau.DeWindows);
        Assert.NotEmpty(noyau.Version);
        Assert.False(PiloteFichier.Decrire(new(@"\??\C:\absent\inconnu.sys", 0, 1)).DeWindows);
    }

    /// <summary>De vrais événements écrits puis relus : la requête, les sources et le rattachement fonctionnent ensemble.</summary>
    [Fact]
    public void LesJournauxReelsSontInterroges()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;   // écrit dans le journal de Windows
        var info = new System.Diagnostics.ProcessStartInfo("eventcreate.exe", "/L SYSTEM /T ERROR /SO nvlddmkm /ID 153 /D \"Essai DepannagePC\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = System.Diagnostics.Process.Start(info)!;
        var texte = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        sortie.WriteLine(texte);
        Assert.Equal(0, p.ExitCode);
        var incident = Assert.Single(LectureArrets.Lire(), a => a.Evenements.Any(e => e.Source == "nvlddmkm"));
        Assert.True(incident.EstGraphique);
        Assert.Contains("Essai DepannagePC", string.Join(" ", incident.Evenements.Select(e => e.Message)));
    }
}
