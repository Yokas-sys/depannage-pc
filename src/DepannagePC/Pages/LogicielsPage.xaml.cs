using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class LogicielsPage : UserControl
{
    private CancellationTokenSource? _telechargement;
    private bool _antivirusGarde;

    public LogicielsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (Boutons.IsEnabled) await ActualiserAsync(); };
    }

    /// <summary>Relit la liste, note les logiciels disparus et repose la question de l'antivirus si besoin.</summary>
    private async Task ActualiserAsync()
    {
        Boutons.IsEnabled = false;
        try
        {
            Statut.Text = "Lecture des logiciels installés...";
            var (liste, antivirus, retires) = await Task.Run(() =>
            {
                var programmes = ProgrammesInstalles.Lister();
                return (programmes, LireAntivirus(), RetraitLogiciels.Constater(programmes));
            });
            Grille.ItemsSource = liste;
            var signales = liste.Count(p => p.Avis is Avis.Retirer or Avis.Antivirus or Avis.Verifier);
            Statut.Text = retires.Count == 0
                ? $"{liste.Count} logiciels installés, {signales} à vérifier."
                : $"Retiré : {string.Join(", ", retires)}. Retrait enregistré dans l'Historique.\n{Antivirus.ConstaterRelais(antivirus)}";
            AfficherAntivirus(antivirus);
        }
        catch (Exception ex)
        {
            Statut.Text = "Lecture impossible : " + ex.Message;
            Journal.Ecrire("Logiciels installés : " + ex);
        }
        finally { Boutons.IsEnabled = true; }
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
                              "Dans le cas contraire, son retrait est conseillé : l'antivirus de Windows est gratuit, plus léger, et prend le relais automatiquement.";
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
                            (BCUninstaller.EstPret ? "" : $"\n\nBCUninstaller va être téléchargé ({BCUninstaller.TailleMo} Mo).") +
                            "\n\nUn point de restauration est créé au préalable.",
                "Désinstaller des logiciels", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;

        Boutons.IsEnabled = PanneauAntivirus.IsEnabled = false;
        try
        {
            if (!await PreparerAsync()) return;
            Statut.Text = "BCUninstaller est ouvert. Fermez-le une fois les désinstallations terminées : la liste se mettra à jour ici.";
            using var bcu = BCUninstaller.Ouvrir();
            await bcu.WaitForExitAsync();
            await ActualiserAsync();
        }
        catch (OperationCanceledException) { Statut.Text = "Téléchargement annulé. Aucun changement n'a été effectué."; }
        catch (Exception ex)
        {
            Journal.Ecrire("BCUninstaller : " + ex);
            Statut.Text = "BCUninstaller n'a pas pu s'ouvrir : " + ex.Message + " Vous pouvez utiliser « Applications de Windows ».";
        }
        finally { Boutons.IsEnabled = PanneauAntivirus.IsEnabled = true; }
    }

    /// <summary>Télécharge l'outil puis crée le point de restauration. Faux si l'utilisateur renonce.</summary>
    private async Task<bool> PreparerAsync()
    {
        // Le téléchargement ne modifie rien : il n'occupe pas le verrou des opérations.
        using (_telechargement = new CancellationTokenSource())
        {
            BoutonAnnuler.Visibility = BCUninstaller.EstPret ? Visibility.Collapsed : Visibility.Visible;
            try
            {
                await BCUninstaller.PreparerAsync(new Progress<double>(p => Statut.Text = $"Téléchargement de BCUninstaller : {p:0} %"), _telechargement.Token);
            }
            finally
            {
                BoutonAnnuler.Visibility = Visibility.Collapsed;
                _telechargement = null;
            }
        }

        var continuer = false;
        var lance = await Operations.EssayerAsync(async () =>
        {
            Statut.Text = "Création du point de restauration...";
            var (ok, message) = await Securite.CreerPointRestaurationAsync("DépannagePC - avant désinstallation");
            continuer = ok || MessageBox.Show(message + "\n\nContinuer malgré tout ?", "Point de restauration",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        });
        if (!lance) Statut.Text = Operations.MessageOccupe;
        else if (!continuer) Statut.Text = "Désinstallation abandonnée. Aucun changement n'a été effectué.";
        return continuer;
    }

    private void Annuler_Click(object s, RoutedEventArgs e) => _telechargement?.Cancel();
    private void Windows_Click(object s, RoutedEventArgs e)
    {
        Liens.Ouvrir("ms-settings:appsfeatures");
        Statut.Text = "Une fois les désinstallations terminées dans Windows, cliquez sur « Actualiser ».";
    }
    private async void Actualiser_Click(object s, RoutedEventArgs e) => await ActualiserAsync();
}
