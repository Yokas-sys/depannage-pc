using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DepannagePC.Pages;
using DepannagePC.Services;
using Xunit;
using Xunit.Abstractions;

namespace DepannagePC.Tests;

/// <summary>
/// Ouvre tous les écrans avec de vraies lignes, sélection comprise, et mesure le contraste de
/// chaque texte avec le fond placé derrière lui (4,5 au minimum, règle WCAG AA).
/// </summary>
[Collection("Historique")]
public class ContrasteTests(ITestOutputHelper sortie)
{
    private const double Minimum = 4.5;

    [Fact]
    public void TousLesTextesSontLisibles()
    {
        Historique.Dossier = Path.Combine(Path.GetTempPath(), "DepannagePC.Tests", Guid.NewGuid().ToString("N"));
        Historique.ProtegerDossier = false;
        Exception? erreur = null;
        var fil = new Thread(() =>
        {
            try { Verifier(); }
            catch (Exception ex) { erreur = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        if (erreur is not null) ExceptionDispatchInfo.Capture(erreur).Throw();
    }

    private void Verifier()
    {
        var appli = new App();
        appli.InitializeComponent();
        var fenetre = new MainWindow();
        var racine = (FrameworkElement)fenetre.Content;
        fenetre.Content = null;   // affiché hors écran : aucun diagnostic réel ne se lance
        var hote = new Border { Child = racine, Background = fenetre.Background };
        TextElement.SetForeground(hote, fenetre.Foreground);

        var defauts = new List<string>();
        var menu = (ListBox)fenetre.FindName("Menu");
        var contenu = (ContentControl)fenetre.FindName("Contenu");
        foreach (var entree in menu.Items.OfType<ListBoxItem>().Where(i => i.Tag is string).ToList())
        {
            menu.SelectedItem = entree;
            var page = (UserControl)contenu.Content;
            Remplir(page);
            Disposer(hote);
            Controler((string)entree.Tag, hote, defauts);
            if (page is ParcoursPage)
            {
                // Avant de commencer, puis en plein parcours, puis avec la comparaison.
                Parcours.Commencer("Le PC est lent depuis un mois", MesureDExemple(9.1, 214, 11, 42), Array.Empty<ProgrammeInstalle>());
                Parcours.Marquer("observer", EtatEtape.Faite);
                Parcours.Marquer("retirer", EtatEtape.Passee);
                ((ParcoursPage)page).Afficher();
                Disposer(hote);
                Controler("parcours-en-cours", hote, defauts);
                Parcours.Courant!.Apres = MesureDExemple(5.6, 158, 4, 61);
                ((ParcoursPage)page).Afficher();
                Disposer(hote);
                Controler("parcours-bilan", hote, defauts);
                fenetre.OuvrirEtape(Parcours.Etapes[3], "nettoyage");
                Remplir((UserControl)contenu.Content);
                Disposer(hote);
                Controler("bandeau-outils", hote, defauts);
                fenetre.OuvrirEtape(Parcours.Etapes[2], "startup");
                Remplir((UserControl)contenu.Content);
                Disposer(hote);
                Controler("bandeau", hote, defauts);
                fenetre.Naviguer("bilan");
                ((BilanPage)contenu.Content).Afficher();
                ((RadioButton)((UserControl)contenu.Content).FindName("Persiste")).IsChecked = true;
                Disposer(hote);
                Controler("bilan-en-cours", hote, defauts);
                foreach (var etape in Parcours.Etapes.Take(5)) Parcours.Marquer(etape.Id, EtatEtape.Faite);
                Parcours.Courant!.Apres = null;
                Parcours.Courant.Technicien = ["Un disque montre des signes de faiblesse."];
                Parcours.Courant.Diagnostic = "2 point(s) à corriger";
                fenetre.Naviguer("parcours");
                ((ParcoursPage)page).Afficher();
                ((FrameworkElement)page.FindName("PanneauRedemarrer")).Visibility = Visibility.Visible;
                Disposer(hote);
                Controler("parcours-suite", hote, defauts);
                ((FrameworkElement)page.FindName("PanneauRedemarrer")).Visibility = Visibility.Collapsed;
                Parcours.Terminer();
                VerifierEnchainement(fenetre, menu);
            }
            if (page is VentilateursPage ventilateurs)
            {
                // Portable sans pilote : prévenu avant toute installation.
                ventilateurs.Afficher(new(new(null, null, []), [], null, null, PiloteInstalle: false, Portable: true));
                Disposer(hote);
                Controler("ventilateurs-portable", hote, defauts);
            }
            if (page is ArretsPage)
            {
                Enfants(page).OfType<ScrollViewer>().First(v => v.ScrollableHeight > 0).ScrollToEnd();
                foreach (var ligne in Enfants(page).OfType<Expander>()) ligne.IsExpanded = true;
                Disposer(hote);
                Controler("arrets-detail", hote, defauts);
            }
            if (page is MethodePage)
            {
                ((ScrollViewer)page.Content).ScrollToEnd();
                Disposer(hote);
                Controler("methode-sources", hote, defauts);
            }
            if (page is DebloatPage)
            {
                foreach (var carte in ((System.Windows.Controls.Primitives.UniformGrid)page.FindName("CartesProfils")).Children.OfType<Border>().Skip(1).Take(1))
                    carte.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                Disposer(hote);
                Controler("debloat-profil", hote, defauts);
                ((TabControl)page.FindName("Onglets")).SelectedIndex = 1;
                Disposer(hote);
                Controler("debloat-applis", hote, defauts);
            }
        }

        // Boutons grisés et info-bulles : états que la page ne montre pas d'elle-même.
        var divers = new StackPanel();
        divers.Children.Add(new Button { Content = "Bouton grisé", IsEnabled = false });
        var bulle = new ToolTip { Content = "Texte d'une info-bulle" };
        divers.Children.Add(new Border { Child = new Button { Content = "Bouton" } });
        hote.Child = divers;
        Disposer(hote);
        Controler("divers", hote, defauts);
        bulle.Measure(new Size(400, 200));
        bulle.Arrange(new Rect(0, 0, 400, 60));
        bulle.UpdateLayout();
        Controler("info-bulle", bulle, defauts);

        Assert.True(defauts.Count == 0, "Textes peu lisibles :\n" + string.Join("\n", defauts.Distinct()));
    }

    /// <summary>Le bouton vert du bandeau, dans la vraie fenêtre : chaque écran ouvert, dans l'ordre, jusqu'à la fin du parcours.</summary>
    private static void VerifierEnchainement(MainWindow fenetre, ListBox menu)
    {
        string Ecran() => (string)((ListBoxItem)menu.SelectedItem).Tag;
        Parcours.Commencer("", MesureDExemple(9, 200, 9, 40), Array.Empty<ProgrammeInstalle>());
        var vus = new List<string>();
        void Suivre(string etape)
        {
            var e = Parcours.Etapes.Single(x => x.Id == etape);
            fenetre.OuvrirEtape(e, e.Ecrans[0].Page);
            for (var i = 0; i < 20 && Ecran() != "parcours"; i++) { vus.Add(Ecran()); fenetre.Avancer(); }
        }
        Suivre("observer");
        Assert.Equal(["diagnostic", "logiciels", "startup", "debloat", "nettoyage"], vus);   // arrêt : redémarrage
        Assert.Equal(Parcours.Redemarrage, Parcours.EtapeEnCours(Parcours.Courant!)!.Id);
        Parcours.Marquer(Parcours.Redemarrage, EtatEtape.Faite);
        vus.Clear();
        Suivre(Parcours.Reparation);
        Assert.Equal(["misesajour", "repair", "pilotes"], vus);   // arrêt : second redémarrage possible
        vus.Clear();
        Suivre("reinstaller");
        Assert.Equal(["logiciels", "bilan"], vus);
        Assert.Null(Parcours.EtapeEnCours(Parcours.Courant!));
        Parcours.Terminer();
    }

    private static Mesure MesureDExemple(double memoire, int processus, int demarrage, double libre) => new()
    {
        Date = DateTime.Now, MemoireUtiliseeGo = memoire, MemoireTotaleGo = 16, Processus = processus, Processeur = 4,
        ProgrammesDemarrage = demarrage, EspaceLibreGo = libre, AllumeDepuisHeures = 80,
    };

    private static void Remplir(UserControl page)
    {
        switch (page)
        {
            case ParcoursPage parcours:
                parcours.Afficher();
                break;
            case LogicielsPage:
                ((FrameworkElement)page.FindName("PanneauAntivirus")).Visibility = Visibility.Visible;
                ((TextBlock)page.FindName("TexteAntivirus")).Text = "Antivirus installé : Avast. L'abonnement est-il payé ?";
                ((TextBlock)page.FindName("Statut")).Text = "4 logiciels installés, 3 à vérifier.";
                ((FrameworkElement)page.FindName("PanneauReinstaller")).Visibility = Visibility.Visible;
                ((ItemsControl)page.FindName("ListeReinstaller")).ItemsSource = new LigneReinstallation[]
                    { new(new() { Nom = "VLC media player", IdWinget = "VideoLAN.VLC", Retire = true }), new(new() { Nom = "Logiciel de comptabilité", Site = "https://exemple.fr" }) };
                Selectionner(page, "Grille", new[] { "Driver Booster 11", "Avast Free Antivirus", "CCleaner", "VLC media player" }.Select(n =>
                {
                    var (avis, raison, source) = ProgrammesInstalles.Evaluer(n);
                    return new ProgrammeInstalle { Nom = n, Editeur = "Un éditeur", TailleMo = 1240, InstalleLe = new(2025, 3, 2), Avis = avis, Raison = raison, Source = source };
                }).ToList());
                break;
            case MisesAJourPage:
                ((TextBlock)page.FindName("Statut")).Text = "3 mises à jour disponibles.";
                ((UIElement)page.FindName("BoutonInstaller")).IsEnabled = true;
                var echec = new LigneInstallation("Mozilla Firefox (x64 fr)", "Logiciel  ·  version 145.0 vers 146.0.1", _ => throw new InvalidOperationException("Le logiciel est ouvert : fermez-le, puis réessayez."));
                var reussie = new LigneInstallation("Mise à jour cumulative pour Windows 11 (KB5072033)", "Windows  ·  820 Mo au maximum", _ => Task.FromResult(true));
                echec.InstallerAsync().Wait();
                reussie.InstallerAsync().Wait();
                ((ItemsControl)page.FindName("Liste")).ItemsSource = new[] { reussie, echec, new LigneInstallation("7-Zip", "Logiciel  ·  version 24.09 vers 25.01", _ => Task.FromResult(false)) };
                break;
            case PilotesPage:
                ((TextBlock)page.FindName("Statut")).Text = "2 périphériques sont en erreur.";
                foreach (var nom in new[] { "BoutonWindows", "BoutonSite" }) ((UIElement)page.FindName(nom)).IsEnabled = true;
                ((ItemsControl)page.FindName("Liste")).ItemsSource = new PeripheriqueEnErreur[] { new("Contrôleur réseau", 28, "Net"), new("Lecteur d'empreintes", 43) };
                break;
            case BilanPage bilan:
                bilan.Afficher();
                break;
            case NettoyagePage:
                ((TextBlock)page.FindName("Statut")).Text = "6,2 Go trouvés, dont 4,1 Go sélectionnés.";
                ((ItemsControl)page.FindName("Liste")).ItemsSource = new[]
                {
                    new CategorieNettoyage { Id = "a", Nom = "Fichiers temporaires", CeQueCest = "Des restes d'installations.", CeQueCaChange = "Rien de visible.", Octets = 4_100_000_000, Selectionne = true },
                    new CategorieNettoyage { Id = "b", Nom = "Corbeille", CeQueCest = "Les fichiers supprimés.", CeQueCaChange = "Ils ne seront plus récupérables.", Octets = 2_100_000_000 },
                };
                break;
            case DiagnosticPage:
                Dialogues.AvertirTechnicien((Border)page.FindName("PanneauTechnicien"), (TextBlock)page.FindName("TitreTechnicien"), (TextBlock)page.FindName("TexteTechnicien"),
                    ["Un disque est défaillant : son contenu peut être perdu."]);
                ((CartesDiagnostic)page.FindName("Cartes")).Resultats = new[]
                {
                    new ResultatDiagnostic(Niveau.Probleme, "Version de Windows plus suivie", "Un détail.", "Mettre à jour"),
                    new ResultatDiagnostic(Niveau.Attention, "Mises à jour en retard", "Un détail.", "Mettre à jour"),
                    ConseilsMateriel.EvaluerMemoire(new[] { new Barrette(2133, 3200, "") }, portable: false)!,
                    ConseilsMateriel.EvaluerEcran(new("Écran", 2560, 1440, 60, 144))!,
                    new ResultatDiagnostic(Niveau.Info, "Santé du disque inconnue", "Un détail."),
                    new ResultatDiagnostic(Niveau.Ok, "Pare-feu actif", "Un détail."),
                };
                break;
            case ArretsPage arrets:
                arrets.Afficher(ArretsTests.Exemple(), 30, null);
                break;
            case RegistrePage:
                ((TextBlock)page.FindName("Statut")).Text = RegistrePage.Resumer(2);
                ((UIElement)page.FindName("BoutonRetirer")).IsEnabled = true;
                ((ItemsControl)page.FindName("Liste")).ItemsSource = new ResteRegistre[]
                {
                    new("Ancien jeu", "Liste des logiciels installés", @"C:\Program Files\Ancien jeu\uninstall.exe", Microsoft.Win32.RegistryHive.LocalMachine, "x", null),
                    new("Mise à jour d'un logiciel", "Lancement au démarrage", @"C:\Program Files\Editeur\maj.exe", Microsoft.Win32.RegistryHive.Users, "x", "y"),
                };
                break;
            case ReseauPage:
                ((TextBlock)page.FindName("Statut")).Text = "Un point à vérifier.";
                ((CartesDiagnostic)page.FindName("Cartes")).Resultats = new[] { ReglagesReseau.EvaluerProxy("127.0.0.1:8080", null, _ => false)!, new ResultatDiagnostic(Niveau.Ok, "Connexion à Internet fonctionnelle", "Wi-Fi, délai de réponse de 14 ms.") };
                var mesures = ServeurDns.Options.Select((o, i) => new MesureDns(o, i == 3 ? null : 38 - 12 * i, i == 0)).ToList();
                ((ItemsControl)page.FindName("ListeDns")).ItemsSource = mesures;
                ((TextBlock)page.FindName("ConseilDns")).Text = ServeurDns.Conseiller(mesures);
                break;
            case InstallerPage installer:
                installer.Afficher(new[] { "Google.Chrome", "7zip.7zip" });
                ((TextBlock)page.FindName("Statut")).Text = "Cochez les logiciels à installer.";
                ((UIElement)page.FindName("BoutonInstaller")).IsEnabled = true;
                break;
            case VentilateursPage ventilateurs:
                ventilateurs.Afficher(new(new(52, 47, new EtatVentilateur[] { new("a", "CPU Fan", 1120, 45), new("b", "System Fan #1", 780, 40), new("c", "System Fan #2", 0, 40) }),
                    new ReglageVentilateur[] { new() { Id = "a", Profil = ProfilVentilateur.Personnalise }, new() { Id = "b", Profil = ProfilVentilateur.Silencieux } },
                    System.ServiceProcess.ServiceControllerStatus.Running, "Température élevée (91 °C) : ventilateurs à pleine vitesse.", true));
                Assert.Equal(2, ((ItemsControl)page.FindName("Liste")).Items.Count);   // la prise vide n'est pas affichée
                break;
            case DashboardPage dashboard:
                dashboard.AfficherEmpechement(TestCharge.Empechement(pilote: false, temperatureLisible: false, secteur: true));
                dashboard.AfficherTest(TestCharge.Evaluer(new(FinTest.Complet, 180, 42, 91, 8, 0)));
                ((FrameworkElement)page.FindName("PanneauPilote")).Visibility = Visibility.Visible;
                Selectionner(page, "Grille", Enumerable.Range(1, 4).Select(i => new LigneCapteur
                    { Id = $"{i}", Composant = "Processeur", Nom = $"Cœur {i}", Type = "Température", Valeur = "45,0 °C" }).ToList());
                break;
            case StartupPage:
                Selectionner(page, "Grille", new[] { "Steam", "OneDrive", "Son Realtek" }.Select(n => new EntreeDemarrage
                {
                    Nom = n, Commande = @"C:\exemple.exe", Emplacement = "Registre", Active = true,
                    RucheApprouve = Microsoft.Win32.RegistryHive.CurrentUser, CleApprouve = "", NomApprouve = n,
                }).ToList());
                break;
            case HistoriquePage:
                Selectionner(page, "Grille", new[] { "TRIM réactivé", "Horloge", "Steam" }
                    .Select(d => new Changement { Module = "Diagnostic", Description = d }).ToList());
                break;
            case RepairPage:
                foreach (var e in LogicalTreeHelper.GetChildren((DependencyObject)page.Content).OfType<Expander>()) e.IsExpanded = true;
                ((TextBlock)page.FindName("Statut")).Text = "Analyse en cours...";
                ((TextBox)page.FindName("Sortie")).Text = "Opération réussie.";
                break;
            case DebloatPage:
                Selectionner(page, "GrilleReglages", Debloat.ListerReglages().Take(4).ToList());
                Selectionner(page, "GrilleApplis", Debloat.ApplisDuCatalogue.Take(4).Select(a => new AppliInstallee
                {
                    Id = a.Id, Nom = a.Nom, NomComplet = "", Emplacement = "", Profil = a.Profil, CeQueCest = a.CeQueCest,
                    SiTuLaRetires = a.SiTuLaRetires, Famille = "", Preinstallee = true,
                }).ToList());
                ((TextBlock)page.FindName("Statut")).Text = "4 réglages déjà en place.";
                break;
        }
    }

    private static void Selectionner<T>(UserControl page, string nom, List<T> lignes)
    {
        var grille = (DataGrid)page.FindName(nom);
        grille.ItemsSource = lignes;
        grille.SelectedIndex = 1;
    }

    private static void Disposer(FrameworkElement e)
    {
        for (var i = 0; i < 2; i++)
        {
            e.Measure(new Size(1100, 720));
            e.Arrange(new Rect(0, 0, 1100, 720));
            e.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }
    }

    // ---------- Mesure ----------

    private void Controler(string ecran, FrameworkElement racine, List<string> defauts)
    {
        var textes = 0;
        foreach (var bloc in Enfants(racine).OfType<TextBlock>().Where(EstVisible))
        {
            var fond = FondDerriere(bloc);
            var couleurs = new List<(string texte, Brush pinceau)>();
            if (bloc.Inlines.Count == 0) couleurs.Add((bloc.Text, bloc.Foreground));
            else couleurs.AddRange(bloc.Inlines.OfType<Run>().Select(r => (r.Text, r.Foreground)));
            foreach (var (texte, pinceau) in couleurs.Where(c => !string.IsNullOrWhiteSpace(c.texte)))
            {
                textes++;
                var contraste = Contraste(((SolidColorBrush)pinceau).Color, fond);
                if (contraste < Minimum)
                    defauts.Add($"{ecran} : « {texte[..Math.Min(40, texte.Length)]} » {((SolidColorBrush)pinceau).Color} sur {fond}, contraste {contraste:0.0}");
            }
        }
        foreach (var zone in Enfants(racine).OfType<TextBox>().Where(EstVisible))
        {
            textes++;
            var contraste = Contraste(((SolidColorBrush)zone.Foreground).Color, ((SolidColorBrush)zone.Background).Color);
            if (contraste < Minimum) defauts.Add($"{ecran} : zone de texte, contraste {contraste:0.0}");
        }
        sortie.WriteLine($"{ecran} : {textes} textes mesurés");
        Assert.True(textes > 0, ecran + " : aucun texte trouvé, la mesure ne vaut rien.");
        Capturer(ecran, racine);
    }

    private static bool EstVisible(UIElement e)
    {
        for (DependencyObject? p = e; p is not null; p = VisualTreeHelper.GetParent(p))
            if (p is UIElement { Visibility: not Visibility.Visible }) return false;
        return e.RenderSize is { Width: > 0, Height: > 0 };
    }

    /// <summary>Superpose les fonds, du plus proche au premier opaque. Tient compte des calques posés sous le texte dans une grille.</summary>
    private static Color FondDerriere(DependencyObject texte)
    {
        var couches = new List<Color>();
        for (var courant = texte; courant is not null; courant = VisualTreeHelper.GetParent(courant))
        {
            if (VisualTreeHelper.GetParent(courant) is Grid grille)
                for (var i = grille.Children.IndexOf((UIElement)courant) - 1; i >= 0; i--)
                    if (grille.Children[i] is Border { Visibility: Visibility.Visible } calque && Grid.GetColumn(calque) == Grid.GetColumn((UIElement)courant))
                        Ajouter(calque.Background, calque.Opacity);
            Ajouter(courant switch { Border b => b.Background, Panel p => p.Background, _ => null }, 1);
            if (couches.Count > 0 && couches[^1].A == 255) break;
        }
        var resultat = Colors.White;   // rien d'opaque : Windows affiche du blanc
        for (var i = couches.Count - 1; i >= 0; i--)
        {
            var c = couches[i];
            byte Melanger(byte haut, byte bas) => (byte)((haut * c.A + bas * (255 - c.A)) / 255);
            resultat = Color.FromRgb(Melanger(c.R, resultat.R), Melanger(c.G, resultat.G), Melanger(c.B, resultat.B));
        }
        return resultat;

        void Ajouter(Brush? pinceau, double opacite)
        {
            if (pinceau is SolidColorBrush s && s.Color.A * opacite > 0)
                couches.Add(Color.FromArgb((byte)(s.Color.A * opacite), s.Color.R, s.Color.G, s.Color.B));
            else if (pinceau is GradientBrush g) couches.Add(g.GradientStops[0].Color);
        }
    }

    private static double Contraste(Color a, Color b)
    {
        static double Canal(byte v) { var c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        static double Luminance(Color c) => 0.2126 * Canal(c.R) + 0.7152 * Canal(c.G) + 0.0722 * Canal(c.B);
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Fact]
    public void LeCalculDeContrasteEstJuste()
    {
        Assert.Equal(21, Contraste(Colors.White, Colors.Black), 1);
        Assert.Equal(1, Contraste(Colors.White, Colors.White), 1);
    }

    private static IEnumerable<DependencyObject> Enfants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var enfant = VisualTreeHelper.GetChild(parent, i);
            yield return enfant;
            foreach (var plus in Enfants(enfant)) yield return plus;
        }
    }

    /// <summary>Sur demande (lancement manuel de la compilation), écrit les écrans en base64 dans le journal.</summary>
    private void Capturer(string ecran, FrameworkElement racine)
    {
        if (Environment.GetEnvironmentVariable("DPC_CAPTURES") != "true") return;
        var image = new RenderTargetBitmap((int)Math.Ceiling(racine.ActualWidth), (int)Math.Ceiling(racine.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(racine);
        var encodeur = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var flux = new MemoryStream();
        encodeur.Save(flux);
        var texte = Convert.ToBase64String(flux.ToArray());
        for (var i = 0; i < texte.Length; i += 4000)
            sortie.WriteLine($"CAPTURE {ecran} {texte.Substring(i, Math.Min(4000, texte.Length - i))}");
    }
}
