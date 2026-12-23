using System.IO;
using DepannagePC.Services;
using Xunit;

namespace DepannagePC.Tests;

/// <summary>v0.9.5 : enchaînement du parcours, limites selon le PC, avis d'un technicien et sources des conseils.</summary>
[Collection("Historique")]
public sealed class ClarteTests : IDisposable
{
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));

    public ClarteTests()
    {
        Historique.Dossier = _dossier;
        Historique.ProtegerDossier = false;
    }

    public void Dispose()
    {
        try { Directory.Delete(_dossier, recursive: true); } catch { }
    }

    private static Etape E(string id) => Parcours.Etapes.Single(e => e.Id == id);
    private static SuiviParcours Commencer() => Parcours.Commencer("Lent", new Mesure(), Array.Empty<ProgrammeInstalle>());

    // ---------- Enchaînement ----------

    [Fact]
    public void UneEtapeNEstFaiteQuApresTousSesOutils()
    {
        var c = Commencer();
        Assert.Equal("nettoyage", Parcours.TerminerOutil(E("alleger"), "debloat")!.Page);
        Assert.Equal(EtatEtape.AFaire, c.Etat("alleger"));
        Assert.Null(Parcours.TerminerOutil(E("alleger"), "nettoyage"));
        Assert.Equal(EtatEtape.Faite, c.Etat("alleger"));
    }

    [Fact]
    public void UnOutilSauteEstProposeEnsuite()
    {
        Commencer();
        Assert.Equal("misesajour", Parcours.TerminerOutil(E("reparer"), "pilotes")!.Page);
        Assert.Equal("repair", Parcours.TerminerOutil(E("reparer"), "misesajour")!.Page);
    }

    [Fact]
    public void LesOutilsFaitsSurviventALaFermeture()
    {
        Commencer();
        Parcours.TerminerOutil(E("alleger"), "debloat");
        Historique.Dossier = _dossier + "-autre";
        Assert.Null(Parcours.Courant);
        Historique.Dossier = _dossier;
        Assert.Equal("nettoyage", Parcours.Courant!.OutilSuivant(E("alleger"))!.Page);
        Parcours.Marquer("alleger", EtatEtape.AFaire);
        Assert.Equal("debloat", Parcours.Courant.OutilSuivant(E("alleger"))!.Page);
    }

    /// <summary>Un parcours commencé avec la v0.9.4 n'a pas les nouvelles informations : il doit rester lisible.</summary>
    [Fact]
    public void UnParcoursDeLaVersionPrecedenteResteLisible()
    {
        Directory.CreateDirectory(_dossier);
        File.WriteAllText(Path.Combine(_dossier, "parcours.json"), """{"Debut":"2026-12-23T10:00:00","Probleme":"Lent","Etats":{"observer":1}}""");
        var c = Parcours.Courant!;
        Assert.Equal(("Lent", "retirer", 0), (c.Probleme, Parcours.EtapeEnCours(c)!.Id, c.Technicien.Count));
        Assert.Equal("logiciels", c.OutilSuivant(E("retirer"))!.Page);
    }

    [Fact]
    public void UneActionPrevuePlusTardEstAnnoncee()
    {
        var majs = Parcours.Reporter(new(Niveau.Attention, "Mises à jour en retard", "Détail.", "Mettre à jour", "misesajour"), E("observer"));
        Assert.Equal((null, "Détail. Prévu à l'étape 6."), (majs.Action, majs.Detail));
        var espace = Parcours.Reporter(new(Niveau.Probleme, "Plein", "Détail.", "Libérer") { Lien = Diagnostic.PageStockage }, E("observer"));
        Assert.Contains("étape 4", espace.Detail);
        // Sans étape correspondante, déjà passée, ou correction immédiate : rien ne change.
        ResultatDiagnostic pilote = new(Niveau.Info, "Température", "Détail.", "Installer", "dashboard");
        Assert.Same(pilote, Parcours.Reporter(pilote, E("observer")));
        ResultatDiagnostic menage = new(Niveau.Attention, "Démarrage", "Détail.", "Voir", "startup");
        Assert.Same(menage, Parcours.Reporter(menage, E("reparer")));
        ResultatDiagnostic trim = new(Niveau.Attention, "TRIM", "Détail.", "Corriger", "repair") { Corriger = () => Task.FromResult("") };
        Assert.Same(trim, Parcours.Reporter(trim, E("observer")));
    }

    [Fact]
    public void LeResumeNeCompteQueCeQuiEstEncoreEnPlace()
    {
        var suivi = new SuiviParcours { Debut = DateTime.Now.AddHours(-1), Diagnostic = "aucun problème détecté" };
        Changement C(string module, string description, bool annule = false, int minutes = 0) =>
            new() { Module = module, Description = description, Annule = annule, Date = DateTime.Now.AddMinutes(minutes) };
        var historique = new[]
        {
            C("Démarrage", "Désactivé au démarrage : Steam"), C("Démarrage", "Réactivé au démarrage : Steam"),
            C("Démarrage", "Désactivé au démarrage : Discord"), C("Démarrage", "Désactivé au démarrage : Zoom", annule: true),
            C("Démarrage", "Désactivé au démarrage : Ancien", minutes: -120),
        };
        Assert.Equal("1 programme désactivé", Parcours.Resumer(E("demarrage"), suivi, historique));
        Assert.Equal("aucun problème détecté", Parcours.Resumer(E("observer"), suivi, historique));
        Assert.Equal("", Parcours.Resumer(E("retirer"), suivi, historique));
        suivi.Actions.AddRange([Nettoyage.Note + "4,1 Go libérés", "Mise à jour installée : A", "Mise à jour installée : B", "Pilote installé : Wi-Fi"]);
        Assert.Equal("4,1 Go libérés", Parcours.Resumer(E("alleger"), suivi, historique));
        Assert.Equal("2 mises à jour installées, 1 pilote installé", Parcours.Resumer(E("reparer"), suivi, historique));
    }

    // ---------- Limites selon le PC ----------

    [Theory]
    [InlineData(3, false)]    // tour
    [InlineData(10, true)]    // portable
    [InlineData(13, false)]   // tout-en-un
    [InlineData(31, true)]    // convertible
    public void LeBoitierIndiqueUnPortable(ushort type, bool attendu) => Assert.Equal(attendu, ConfigurationPc.EstBoitierPortable(type));

    [Fact]
    public void LesVerificationsNonPrevuesSontAnnoncees()
    {
        Assert.Contains("batterie (ce PC n'en a pas)", ConfigurationPc.Expliquer(false, false).Detail);
        var portable = ConfigurationPc.Expliquer(true, true).Detail;
        Assert.Contains("vitesse de la mémoire", portable);
        Assert.Contains("session à distance", portable);
    }

    [Fact]
    public void LeTestDitPourquoiIlEstImpossible()
    {
        Assert.Null(TestCharge.Empechement(pilote: true, temperatureLisible: true, secteur: true));
        Assert.Contains("Branchez", TestCharge.Empechement(true, true, false));
        Assert.Contains("Non disponible sur ce PC", TestCharge.Empechement(true, false, true));
        Assert.Contains("pilote", TestCharge.Empechement(false, false, true));
    }

    // ---------- Technicien ----------

    [Fact]
    public void SeulsLesSignesSerieuxConseillentUnTechnicien()
    {
        static string? Avis(ResultatDiagnostic r) => r.Technicien;
        Assert.NotNull(Avis(SanteMateriel.EvaluerDisque(new("SSD", 2))));
        Assert.NotNull(Avis(SanteMateriel.EvaluerDisque(new("SSD", 0, Usure: 97))));
        Assert.NotNull(Avis(SanteMateriel.EvaluerDisque(new("HDD", 0, ErreursNonCorrigees: 4))));
        Assert.Null(Avis(SanteMateriel.EvaluerDisque(new("SSD", 0, Usure: 12))));
        Assert.Null(Avis(SanteMateriel.EvaluerDisque(new("Clé USB", 5))));
        Assert.NotNull(Avis(Diagnostic.EvaluerTemperature([92])));
        Assert.Null(Avis(Diagnostic.EvaluerTemperature([80])));
        List<Incident> Bleus(int n) => Enumerable.Range(1, n).Select(i => new Incident(GenrePlantage.EcranBleu, DateTime.Now.AddDays(-i), "0x9f")).ToList();
        Assert.Empty(AvisTechnicien.Raisons(Plantages.Evaluer(Bleus(2))));
        Assert.Single(AvisTechnicien.Raisons(Plantages.Evaluer(Bleus(3))));
        Assert.Single(AvisTechnicien.Raisons(Plantages.Evaluer([new(GenrePlantage.MaterielGrave, DateTime.Now)])));
        Assert.Null(AvisTechnicien.Rediger([]));
    }

    [Theory]
    [InlineData(Resultat.Persiste, true)]
    [InlineData(Resultat.Resolu, false)]
    public void LeBilanConseilleUnTechnicienSiLeProblemePersiste(Resultat resultat, bool attendu)
    {
        var html = Bilan.EnHtml(new() { Pc = "PC", Windows = "Windows 11", Debut = DateTime.Now, Fin = DateTime.Now, Resultat = resultat, ASurveiller = [] });
        Assert.Equal(attendu, html.Contains("informaticien de proximit"));
    }

    // ---------- Sources ----------

    [Fact]
    public void AucunRetraitSansSourcePublique()
    {
        foreach (var nom in new[] { "Advanced SystemCare 17", "Driver Booster 11", "Wave Browser", "OneLaunch", "Reimage Repair", "Restoro", "Adobe Flash Player 32", "Microsoft Silverlight", "QuickTime 7", "Java 7 Update 80", "Java(TM) 6 Update 45", "Skype" })
        {
            var (avis, _, source) = ProgrammesInstalles.Evaluer(nom);
            Assert.True(avis == Avis.Retirer, nom);
            Assert.StartsWith("https://", source.Adresse);
            Assert.Contains(source, Sources.Toutes);
        }
        foreach (var nom in new[] { "Web Companion", "Driver Easy", "CCleaner", "Adobe Shockwave Player 12", "Windows Live Mail" })
            Assert.Equal(Avis.Verifier, ProgrammesInstalles.Evaluer(nom).Avis);
    }

    /// <summary>Contrôle toute la liste, y compris un nom ajouté plus tard.</summary>
    [Fact]
    public void ChaqueGroupeARetirerAUneSource() =>
        Assert.DoesNotContain(ProgrammesInstalles.AvisEtSources, g => g.Avis == Avis.Retirer && g.Source.Adresse is null);
}
