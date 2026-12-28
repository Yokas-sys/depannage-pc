using System.Windows;
using System.Windows.Controls;
using DepannagePC.Pages;
using DepannagePC.Services;

namespace DepannagePC;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();

    public MainWindow()
    {
        InitializeComponent();
        Height = Math.Min(800, SystemParameters.WorkArea.Height);   // tout le menu visible, sans dépasser d'un petit écran
        var machine = $"{Environment.MachineName}\n{System.Runtime.InteropServices.RuntimeInformation.OSDescription}";
        InfoMachine.Text = machine;
        Naviguer(EcranDemande() ?? "parcours");
        Loaded += async (_, _) =>
        {
            // Sur un PC d'entreprise hors réseau, Windows peut mettre plusieurs secondes à donner le nom du compte.
            var compte = await Task.Run(() => Utilisateur.Nom);
            InfoMachine.Text = $"{machine}\nCompte visé : {compte}";
            if (Utilisateur.EstAutreCompte)
                MessageBox.Show(
                    $"La session ouverte est celle de {Utilisateur.Nom}, mais DépannagePC a été lancé avec le compte {Utilisateur.NomCompteExecution}.\n\n" +
                    $"Les réglages et le démarrage s'appliquent bien à {Utilisateur.Nom}. Le retrait d'applications est désactivé, " +
                    "car Windows ne permettrait pas de les réinstaller depuis ce compte.",
                    "Compte de la session", MessageBoxButton.OK, MessageBoxImage.Information);
        };
    }

    /// <summary>« --ecran diagnostic » ouvre directement un outil (mesures automatiques, raccourcis).</summary>
    private static string? EcranDemande()
    {
        var arguments = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(arguments, "--ecran");
        return i >= 0 && i + 1 < arguments.Length ? arguments[i + 1] : null;
    }

    private void Menu_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Menu.SelectedItem is not ListBoxItem { Tag: string tag }) return;
        if (!_pages.TryGetValue(tag, out var page))
        {
            page = tag switch
            {
                "parcours" => new ParcoursPage(),
                "diagnostic" => new DiagnosticPage(),
                "arrets" => new ArretsPage(),
                "logiciels" => new LogicielsPage(),
                "installer" => new InstallerPage(),
                "nettoyage" => new NettoyagePage(),
                "pilotes" => new PilotesPage(),
                "registre" => new RegistrePage(),
                "reseau" => new ReseauPage(),
                "bilan" => new BilanPage(),
                "dashboard" => new DashboardPage(),
                "ventilateurs" => new VentilateursPage(),
                "misesajour" => new MisesAJourPage(),
                "repair" => new RepairPage(),
                "startup" => new StartupPage(),
                "debloat" => new DebloatPage(),
                "history" => new HistoriquePage(),
                "log" => new LogPage(),
                "methode" => new MethodePage(),
                _ => throw new InvalidOperationException(tag)
            };
            _pages[tag] = page;
        }
        if (page is LogPage log) log.Recharger();
        Contenu.Content = page;
        if (tag == "parcours") _etape = null;
        AfficherBandeau();
    }

    public void Naviguer(string tag)
    {
        // Un écran inconnu (argument mal tapé) ramène au parcours, jamais à une fenêtre vide.
        var entrees = Menu.Items.OfType<ListBoxItem>().Where(i => i.Tag is string).ToList();
        Menu.SelectedItem = entrees.FirstOrDefault(i => (string)i.Tag == tag) ?? entrees[0];
    }

    // ---------- Parcours ----------

    private Etape? _etape;
    private string _outil = "";

    /// <summary>Un outil de l'étape, tel que le montre le bandeau.</summary>
    private sealed record OutilBandeau(string Texte, string Page, string Fond, string Encre);

    /// <summary>L'étape pendant laquelle un outil est ouvert, ou null depuis le menu.</summary>
    public Etape? EtapeOuverte => _etape;

    /// <summary>Ouvre l'écran d'une étape ; le bandeau reste affiché jusqu'au retour au parcours.</summary>
    public void OuvrirEtape(Etape etape, string ecran)
    {
        (_etape, _outil) = (etape, ecran);
        Naviguer(ecran);
        AfficherBandeau();
    }

    private void AfficherBandeau()
    {
        Bandeau.Visibility = _etape is null ? Visibility.Collapsed : Visibility.Visible;
        if (_etape is not { } etape) return;
        var suivi = Parcours.Courant;
        TexteBandeau.Text = $"Étape {etape.Numero} sur {Parcours.Etapes.Count} : {etape.Titre}";
        ADireBandeau.Text = $"À expliquer : « {etape.ADire} »";
        ADireBandeau.Visibility = etape.ADire is null ? Visibility.Collapsed : Visibility.Visible;
        OutilsBandeau.Visibility = etape.Ecrans.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        OutilsBandeau.ItemsSource = etape.Ecrans.Select((o, i) =>
        {
            var texte = suivi?.OutilFait(etape, o) == true ? "✓ " + o.Texte : $"{i + 1}. {o.Texte}";
            return o.Page == _outil ? new OutilBandeau(texte, o.Page, "#F3F4F6", "#1E3A6E") : new OutilBandeau(texte, o.Page, "#374151", "#F3F4F6");
        }).ToList();
        var reste = etape.Ecrans.FirstOrDefault(o => o.Page != _outil && suivi?.OutilFait(etape, o) != true);
        BoutonSuivant.Content = reste is not null ? "Suivant : " + reste.Texte : etape == Parcours.Etapes[^1] ? "Terminer l'étape" : "Étape suivante";
        BoutonSuivant.ToolTip = reste is not null ? "Valide cet outil et ouvre le suivant de la même étape." : "Marque cette étape comme faite et passe à la suite.";
    }

    private void OutilBandeau_Click(object sender, RoutedEventArgs e)
    {
        if (_etape is { } etape && sender is Button { DataContext: OutilBandeau o }) OuvrirEtape(etape, o.Page);
    }

    private void Suivant_Click(object sender, RoutedEventArgs e) => Avancer();

    /// <summary>
    /// Outil suivant de l'étape, sinon premier outil de l'étape suivante. Le parcours s'affiche quand il a quelque
    /// chose à dire : redémarrage à l'étape 5, second redémarrage après les mises à jour, fin du parcours.
    /// </summary>
    internal void Avancer()
    {
        if (_etape is not { } etape) return;
        EcranEtape? suivant;
        try { suivant = Parcours.TerminerOutil(etape, _outil); }
        catch (Exception ex)
        {
            Journal.Ecrire("Avancement du parcours : " + ex);
            MessageBox.Show("L'avancement n'a pas pu être enregistré : " + ex.Message, "Parcours", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (suivant is not null) OuvrirEtape(etape, suivant.Page);
        else if (etape.Id != Parcours.Reparation && Parcours.Courant is { } c && Parcours.EtapeEnCours(c) is { } suite &&
                 suite.Numero > etape.Numero && c.OutilSuivant(suite) is { } premier) OuvrirEtape(suite, premier.Page);
        else Naviguer("parcours");
    }

    private void RetourParcours_Click(object sender, RoutedEventArgs e) => Naviguer("parcours");

    private async void PointRestauration_Click(object sender, RoutedEventArgs e)
    {
        var bouton = (Button)sender;
        bouton.IsEnabled = false;
        try
        {
            var (ok, message) = await Securite.CreerPointRestaurationAsync("DépannagePC - manuel");
            MessageBox.Show(message, "Point de restauration", MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { bouton.IsEnabled = true; }
    }

    /// <summary>Fermer en pleine modification laisserait un changement fait mais absent de l'Historique.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (Operations.EnCours && MessageBox.Show(
                "Une opération est en cours. Si vous fermez maintenant, elle peut rester incomplète et ne plus être annulable.\n\nFermer malgré tout ?",
                "Opération en cours", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var p in _pages.Values.OfType<IDisposable>()) p.Dispose();
        Capteurs.Partage.Dispose();
        base.OnClosed(e);
    }
}
