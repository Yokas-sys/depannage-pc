using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Un logiciel de la liste « À réinstaller », avec ce qu'il reste à faire.</summary>
public sealed record LigneReinstallation(LogicielAReinstaller Logiciel)
{
    public string Etat => Logiciel.Retire ? " : désinstallé, à réinstaller." : " : encore installé. Désinstallez-le d'abord avec BCUninstaller.";
    public string Texte => Logiciel.IdWinget is not null ? "Réinstaller" : "Site de l'éditeur";
    public Visibility Visible => Logiciel.Retire && (Logiciel.IdWinget ?? Logiciel.Site) is not null ? Visibility.Visible : Visibility.Collapsed;
}

public partial class LogicielsPage : UserControl
{
    private readonly LanceurOutil _lanceur;
    private bool _antivirusGarde;

    public LogicielsPage()
    {
        InitializeComponent();
        _lanceur = new(Statut, BoutonAnnuler);
        Loaded += async (_, _) => { if (Boutons.IsEnabled) await OccuperAsync(ActualiserAsync); };
    }

    /// <summary>Relit la liste, note les logiciels disparus et repose la question de l'antivirus si besoin.</summary>
    private async Task ActualiserAsync()
    {
        try
        {
            Statut.Text = "Lecture des logiciels installés...";
            var (liste, antivirus, retires) = await Task.Run(() =>
            {
                var programmes = ProgrammesInstalles.Lister();
                Reinstallation.Suivre(programmes);
                return (programmes, LireAntivirus(), RetraitLogiciels.Constater(programmes));
            });
            Grille.ItemsSource = liste;
            var signales = liste.Count(p => p.Avis is Avis.Retirer or Avis.Antivirus or Avis.Verifier);
            Statut.Text = retires.Count == 0
                ? $"{liste.Count} logiciels installés, {signales} à vérifier."
                : $"Retiré : {string.Join(", ", retires)}. Retrait enregistré dans l'Historique.\n{Antivirus.ConstaterRelais(antivirus)}";
            AfficherAntivirus(antivirus);
            AfficherReinstallations();
        }
        catch (Exception ex)
        {
            Statut.Text = "Lecture impossible : " + ex.Message;
            Journal.Ecrire("Logiciels installés : " + ex);
        }
    }

    private static List<ProduitAntivirus> LireAntivirus()
    {
        try { return Antivirus.Lire(); }
        catch (System.Management.ManagementException ex)
        {
            Journal.Ecrire("Centre de sécurité : " + ex.Message);   // absent de Windows Server
            return new();
        }
    }

    // ---------- Antivirus ----------

    /// <summary>L'appli ne peut pas savoir si un abonnement est payé : elle demande.</summary>
    private void AfficherAntivirus(List<ProduitAntivirus> antivirus)
    {
        var tiers = antivirus.Where(a => !a.EstDefender).Select(a => a.Nom).Distinct().ToList();
        var garde = _antivirusGarde || Parcours.Courant is { AntivirusPaye: true };
        PanneauAntivirus.Visibility = tiers.Count > 0 && !garde ? Visibility.Visible : Visibility.Collapsed;
        TexteAntivirus.Text = $"Antivirus installé : {string.Join(", ", tiers)}. L'abonnement est-il payé ? " +
                              "Dans le cas contraire, son retrait est conseillé : l'antivirus de Windows, gratuit, prend le relais.";
    }

    private void AntivirusPaye_Click(object s, RoutedEventArgs e)
    {
        _antivirusGarde = true;
        if (Parcours.Courant is { } c)
        {
            c.AntivirusPaye = true;
            Parcours.Enregistrer();
        }
        PanneauAntivirus.Visibility = Visibility.Collapsed;
    }

    private async void AntivirusNonPaye_Click(object s, RoutedEventArgs e) => await DesinstallerAsync(
        "Dans BCUninstaller, cochez l'antivirus puis cliquez sur « Désinstaller ». Un redémarrage sera probablement demandé : Defender prend ensuite le relais.\n\n");

    // ---------- Désinstallation ----------

    private async void Bcu_Click(object s, RoutedEventArgs e) => await DesinstallerAsync("");

    private async Task DesinstallerAsync(string consigne)
    {
        if (!Boutons.IsEnabled) return;
        if (MessageBox.Show(consigne + "Une désinstallation ne peut pas être annulée : retirez uniquement les logiciels dont l'utilisateur n'a plus besoin. " +
                            "L'Historique conservera la liste des logiciels retirés." +
                            LanceurOutil.AvisTelechargement(OutilPortable.BCUninstaller) +
                            "\n\nUn point de restauration est créé au préalable.",
                "Désinstaller des logiciels", MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK)
            await OccuperAsync(() => OuvrirBcuAsync("Fermez-le une fois les désinstallations terminées : la liste se mettra à jour ici."));
    }

    /// <summary>Vrai si BCUninstaller a été ouvert puis fermé ; la liste est alors relue.</summary>
    private async Task<bool> OuvrirBcuAsync(string pendant)
    {
        if (!await _lanceur.UtiliserAsync(OutilPortable.BCUninstaller, "désinstallation", pendant, "Vous pouvez utiliser « Applications de Windows ».")) return false;
        await ActualiserAsync();
        return true;
    }

    private async Task OccuperAsync(Func<Task> action)
    {
        Occuper(true);
        try { await action(); }
        catch (Exception ex)
        {
            Journal.Ecrire("Logiciels installés : " + ex);
            Statut.Text = ex.Message;
        }
        finally { Occuper(false); }
    }

    private void Occuper(bool occupe) => Boutons.IsEnabled = PanneauAntivirus.IsEnabled = PanneauReinstaller.IsEnabled = !occupe;

    // ---------- Réinstallation propre ----------

    private void Grille_SelectionChanged(object s, SelectionChangedEventArgs e) => BoutonReinstaller.IsEnabled = Grille.SelectedItem is not null;

    private async void ReinstallerSelection_Click(object s, RoutedEventArgs e)
    {
        if (Grille.SelectedItem is ProgrammeInstalle p) await OccuperAsync(() => ReinstallerProprementAsync(p));
    }

    private async Task ReinstallerProprementAsync(ProgrammeInstalle programme)
    {
        Statut.Text = $"Recherche de {programme.Nom} dans le catalogue de winget...";
        var logiciel = await Reinstallation.PreparerAsync(programme);
        var suite = logiciel.IdWinget is not null ? "sa dernière version sera réinstallée automatiquement"
            : logiciel.Site is not null ? "vous pourrez le télécharger sur le site de l'éditeur"
            : "il faudra le réinstaller vous-même : vérifiez que l'installeur est disponible";
        if (MessageBox.Show($"Réinstaller {programme.Nom} ?\n\n" +
                            $"1. BCUninstaller s'ouvre : cochez ce logiciel, désinstallez-le et acceptez la suppression des fichiers résiduels.\n2. À la fermeture de BCUninstaller, {suite}.\n\n" +
                            "Ses réglages peuvent être perdus. Vérifiez au préalable que la clé de licence, les mots de passe et les données importantes sont sauvegardés." +
                            LanceurOutil.AvisTelechargement(OutilPortable.BCUninstaller) + "\n\nUn point de restauration est créé au préalable.",
                "Réinstaller un logiciel", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
        {
            Statut.Text = "Réinstallation abandonnée. Aucun changement n'a été effectué.";
            return;
        }
        Reinstallation.Ajouter(logiciel);
        if (!await OuvrirBcuAsync($"Désinstallez {programme.Nom}, puis fermez BCUninstaller."))
        {
            Reinstallation.Oublier(logiciel);   // rien n'a été désinstallé
            return;
        }
        if (logiciel is { Retire: true, IdWinget: not null }) await ReinstallerAsync(logiciel);
    }

    private async void Reinstaller_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button { DataContext: LigneReinstallation { Logiciel: var logiciel } }) return;
        if (logiciel.IdWinget is not null) await OccuperAsync(() => ReinstallerAsync(logiciel));
        else if (logiciel.Site is not null)
        {
            Liens.Ouvrir(logiciel.Site);
            Statut.Text = "Téléchargez et installez le logiciel depuis le site de l'éditeur, puis cliquez sur « Actualiser ».";
        }
    }

    private async Task ReinstallerAsync(LogicielAReinstaller logiciel)
    {
        Statut.Text = $"Réinstallation de {logiciel.Nom} en cours...";
        string? echec = null;
        var lance = await Operations.EssayerAsync(async () =>
        {
            try { await Reinstallation.ReinstallerAsync(logiciel); }
            catch (InvalidOperationException ex) { echec = ex.Message; }
        });
        await ActualiserAsync();
        Statut.Text = !lance ? Operations.MessageOccupe
            : echec is null ? $"{logiciel.Nom} est réinstallé. Ouvrez-le pour vérifier qu'il fonctionne."
            : $"{logiciel.Nom} n'a pas pu être réinstallé. {echec} Il reste dans la liste « À réinstaller ».";
    }

    private void Oublier_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button { DataContext: LigneReinstallation l }) return;
        Reinstallation.Oublier(l.Logiciel);
        AfficherReinstallations();
    }

    private void AfficherReinstallations()
    {
        var lignes = Reinstallation.EnAttente.Select(l => new LigneReinstallation(l)).ToList();
        ListeReinstaller.ItemsSource = lignes;
        PanneauReinstaller.Visibility = lignes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- Autres boutons ----------

    private void Pourquoi_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button { DataContext: ProgrammeInstalle p }) return;
        var texte = Sources.Expliquer(p);
        if (p.Source.Adresse is not { } adresse) MessageBox.Show(texte, "Pourquoi ce conseil ?", MessageBoxButton.OK, MessageBoxImage.Information);
        else if (MessageBox.Show(texte + "\n\nOuvrir la page de la source (en anglais) ?", "Pourquoi ce conseil ?", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) == MessageBoxResult.Yes)
            Liens.Ouvrir(adresse);
    }

    private void Annuler_Click(object s, RoutedEventArgs e) => _lanceur.Annuler();
    private void Windows_Click(object s, RoutedEventArgs e)
    {
        Liens.Ouvrir("ms-settings:appsfeatures");
        Statut.Text = "Une fois les désinstallations terminées dans Windows, cliquez sur « Actualiser ».";
    }
    private async void Actualiser_Click(object s, RoutedEventArgs e) => await OccuperAsync(ActualiserAsync);
}
