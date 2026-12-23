using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class PilotesPage : UserControl
{
    private readonly LanceurOutil _lanceur;
    private List<PeripheriqueEnErreur> _erreurs = new();
    private string? _site;
    private bool _occupe;
    /// <summary>Snappy n'est proposé qu'après Windows Update, dont les pilotes sont vérifiés par Microsoft.</summary>
    private bool _windowsEssaye;

    public PilotesPage()
    {
        InitializeComponent();
        _lanceur = new(Statut, BoutonAnnuler);
        Loaded += async (_, _) => await OccuperAsync("Lecture des périphériques...", async () => Resumer(await RelireAsync(), _erreurs.Count));
    }

    /// <summary>Relit les périphériques en erreur et renvoie ceux qui fonctionnent désormais.</summary>
    private async Task<List<string>> RelireAsync()
    {
        var avant = _erreurs;
        (_erreurs, (var fabricant, _site)) = await Task.Run(() => (Pilotes.Lister(), Pilotes.Fabricant()));
        Liste.ItemsSource = _erreurs;
        BoutonSite.Content = "3. Site " + (fabricant ?? "du fabricant");
        BoutonRedemarrer.Visibility = _erreurs.Any(p => p.Code == 14) ? Visibility.Visible : BoutonRedemarrer.Visibility;
        var repares = Comparer(avant, _erreurs);
        foreach (var nom in repares) Parcours.Noter("Pilote installé : " + nom);
        return repares;
    }

    internal static List<string> Comparer(IEnumerable<PeripheriqueEnErreur> avant, IReadOnlyCollection<PeripheriqueEnErreur> apres) =>
        avant.Where(a => apres.All(p => p.Id != a.Id)).Select(a => a.Nom).ToList();

    internal static string Resumer(IReadOnlyCollection<string> repares, int restants) =>
        (repares.Count > 0 ? $"Fonctionne désormais : {string.Join(", ", repares)}. " : "") + restants switch
        {
            0 => "Windows ne signale aucun périphérique en erreur : aucun pilote à installer.",
            1 => "Un périphérique est en erreur.",
            _ => $"{restants} périphériques sont en erreur.",
        };

    // ---------- 1. Windows Update ----------

    private async void Windows_Click(object s, RoutedEventArgs e) => await OccuperAsync("Recherche dans Windows Update (une à deux minutes)...", async () =>
    {
        // Même en cas d'échec, l'étape a été tentée : Snappy devient accessible.
        _windowsEssaye = true;
        List<MiseAJourWindows> proposes;
        try { proposes = await MisesAJourWindows.ChercherPilotesAsync(); }
        catch (InvalidOperationException ex) when (_erreurs.Any(p => p.Classe.Equals("Net", StringComparison.OrdinalIgnoreCase)))
        {
            return ex.Message + " Si c'est la carte réseau qui est en erreur, téléchargez son pilote sur le site du fabricant depuis un autre PC, puis copiez-le avec une clé USB.";
        }
        var pilotes = Choisir(_erreurs, proposes);
        if (pilotes.Count == 0)
            return MisesAJourWindows.PilotesBloques()
                ? "Les pilotes de Windows Update sont bloqués par un réglage du PC. S'il vient de DépannagePC, annulez « Bloquer les pilotes via Windows Update » dans l'Historique, puis réessayez."
                : "Windows Update n'a pas de pilote pour ces périphériques. Essayez Snappy Driver Installer.";
        if (MessageBox.Show("Pilotes trouvés :\n- " + string.Join("\n- ", pilotes.Select(p => p.Titre)) +
                            "\n\nLes installer ? L'écran peut clignoter ou le réseau se couper quelques secondes. Un point de restauration est créé au préalable.",
                "Installer les pilotes", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return "Installation abandonnée. Aucun changement n'a été effectué.";

        var message = "";
        return await Operations.EssayerAsync(async () => message = await InstallerAsync(pilotes)) ? message : Operations.MessageOccupe;
    });

    /// <summary>Uniquement les pilotes destinés à un périphérique en erreur : les autres remplaceraient un pilote qui fonctionne.</summary>
    internal static List<MiseAJourWindows> Choisir(IReadOnlyCollection<PeripheriqueEnErreur> erreurs, IEnumerable<MiseAJourWindows> proposes)
    {
        var materiels = erreurs.SelectMany(p => p.Materiels).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return proposes.Where(m => materiels.Contains(m.Materiel)).DistinctBy(m => m.Titre).ToList();
    }

    private async Task<string> InstallerAsync(List<MiseAJourWindows> pilotes)
    {
        Statut.Text = "Création du point de restauration...";
        if (!await Dialogues.PointRestaurationAsync("pilotes")) return "Installation abandonnée. Aucun changement n'a été effectué.";
        var echecs = new List<string>();
        foreach (var p in pilotes)
        {
            Statut.Text = "Installation : " + p.Titre;
            try
            {
                if (await MisesAJourWindows.InstallerAsync(p, _ => { })) BoutonRedemarrer.Visibility = Visibility.Visible;
                Journal.Ecrire("Pilote installé : " + p.Titre);
            }
            catch (InvalidOperationException ex)
            {
                Journal.Ecrire($"Pilote « {p.Titre} » : {ex.Message}");
                echecs.Add($"{p.Titre} : {ex.Message}");
            }
        }
        var bilan = Resumer(await RelireAsync(), _erreurs.Count);
        return echecs.Count == 0 ? bilan : bilan + "\nÉchec : " + string.Join("\n", echecs);
    }

    // ---------- 2. Snappy Driver Installer ----------

    private async void Snappy_Click(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show("Dans Snappy Driver Installer :\n\n" +
                            "1. Choisissez « Télécharger les index uniquement ». Télécharger tous les pilotes prendrait plusieurs dizaines de Go.\n" +
                            "2. Cochez uniquement les périphériques affichés ici en erreur, puis lancez l'installation.\n" +
                            "3. Fermez Snappy : la liste se mettra à jour ici.\n\n" +
                            "Ne remplacez pas les autres pilotes, même si une version plus récente est proposée. Un point de restauration est créé au préalable." +
                            LanceurOutil.AvisTelechargement(OutilPortable.Snappy),
                "Snappy Driver Installer", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;

        await OccuperAsync("", async () => await _lanceur.UtiliserAsync(OutilPortable.Snappy, "pilotes",
                $"Installez uniquement : {string.Join(", ", _erreurs.Select(p => p.Nom))}. Fermez-le ensuite.", "Essayez le site du fabricant.")
            ? Resumer(await RelireAsync(), _erreurs.Count) + (_erreurs.Count > 0 ? " Si l'installation vient d'avoir lieu, redémarrez le PC. Sinon, essayez le site du fabricant." : "")
            : Statut.Text);
    }

    private void Annuler_Click(object s, RoutedEventArgs e) => _lanceur.Annuler();

    // ---------- 3. Fabricant ----------

    private void Site_Click(object s, RoutedEventArgs e)
    {
        if (_site is null) return;
        Liens.Ouvrir(_site);
        Statut.Text = "Cherchez le modèle exact du PC, puis téléchargez le pilote du périphérique concerné. Une fois l'installation terminée, cliquez sur « Actualiser ».";
    }

    // ---------- Commun ----------

    private async void Actualiser_Click(object s, RoutedEventArgs e) =>
        await OccuperAsync("Lecture des périphériques...", async () => Resumer(await RelireAsync(), _erreurs.Count));

    private void Redemarrer_Click(object s, RoutedEventArgs e) => Dialogues.Redemarrer();

    /// <summary>Exécute l'action avec les boutons bloqués, puis affiche le message qu'elle renvoie.</summary>
    private async Task OccuperAsync(string pendant, Func<Task<string>> action)
    {
        if (_occupe) return;
        _occupe = true;
        Boutons.IsEnabled = false;
        Progression.Visibility = Visibility.Visible;
        Statut.Text = pendant;
        try { Statut.Text = await action(); }
        catch (Exception ex)
        {
            Journal.Ecrire("Pilotes : " + ex);
            Statut.Text = ex.Message;
        }
        finally
        {
            _occupe = false;
            Boutons.IsEnabled = true;
            Progression.Visibility = Visibility.Collapsed;
            BoutonWindows.IsEnabled = _erreurs.Count > 0;
            BoutonSnappy.IsEnabled = _erreurs.Count > 0 && _windowsEssaye;
            BoutonSite.IsEnabled = _erreurs.Count > 0 && _site is not null;
        }
    }
}
