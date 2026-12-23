using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class InstallerPage : UserControl
{
    private List<LigneInstallation> _lignes = new();
    private bool _arreter;

    public InstallerPage()
    {
        InitializeComponent();
        // Une seule lecture : revenir sur l'écran ne doit pas effacer les résultats affichés.
        RoutedEventHandler? premier = null;
        Loaded += premier = async (_, _) => { Loaded -= premier; await ChargerAsync(); };
    }

    private async Task ChargerAsync()
    {
        Occuper(true, "Recherche des logiciels déjà installés...");
        var message = "Cochez les logiciels à installer.";
        var presents = new List<string>();
        try { presents = await Winget.ListerIdsInstallesAsync(); }
        catch (Exception ex)
        {
            Journal.Ecrire("Logiciels déjà installés : " + ex.Message);
            message = ex.Message;
        }
        Afficher(presents);
        Occuper(false, message);
    }

    internal void Afficher(IReadOnlyCollection<string> presents) =>
        Liste.ItemsSource = _lignes = LogicielsProposes.Catalogue.Select(l => LigneInstallation.De(l, Winget.Contient(presents, l.Id))).ToList();

    private async void Installer_Click(object s, RoutedEventArgs e)
    {
        var choix = _lignes.Where(l => l is { Selectionne: true, Installee: false }).ToList();
        if (choix.Count == 0) { Statut.Text = "Cochez au moins un logiciel."; return; }
        if (MessageBox.Show($"Installer {(choix.Count == 1 ? "ce logiciel" : $"ces {choix.Count} logiciels")} ?\n\n{string.Join("\n", choix.Select(l => "• " + l.Nom))}\n\n" +
                "En continuant, vous acceptez les conditions d'utilisation de leurs éditeurs. L'opération peut durer plusieurs minutes.",
                "Installer des logiciels", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;

        Occuper(true, "Préparation...");
        _arreter = false;
        BoutonArreter.IsEnabled = true;
        BoutonArreter.Visibility = Visibility.Visible;
        var message = "";
        try
        {
            if (!await Operations.EssayerAsync(async () =>
                {
                    if (await LigneInstallation.InstallerToutAsync(choix, "Logiciel", t => Statut.Text = t, () => _arreter)) BoutonRedemarrer.Visibility = Visibility.Visible;
                    message = Conclure(choix.Count(l => l.Installee), choix.Count, _arreter);
                })) message = Operations.MessageOccupe;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Installation de logiciels : " + ex);
            message = "L'installation s'est arrêtée : " + ex.Message;
        }
        BoutonArreter.Visibility = Visibility.Collapsed;
        Occuper(false, message);
    }

    internal static string Conclure(int installes, int demandes, bool arrete) =>
        installes == demandes ? "Tous les logiciels choisis sont installés."
        : arrete ? $"Arrêt demandé : {installes} logiciel(s) installé(s) sur {demandes}."
        : $"{installes} logiciel(s) installé(s) sur {demandes}. La raison de chaque échec est indiquée dans la liste.";

    private void Arreter_Click(object s, RoutedEventArgs e)
    {
        _arreter = true;
        BoutonArreter.IsEnabled = false;
        Statut.Text += "\nArrêt demandé : l'installation en cours se termine.";
    }

    private void Occuper(bool occupe, string message)
    {
        Liste.IsEnabled = !occupe;
        BoutonInstaller.IsEnabled = !occupe && _lignes.Any(l => !l.Installee);
        Progression.Visibility = occupe ? Visibility.Visible : Visibility.Collapsed;
        Statut.Text = message;
    }

    private void Redemarrer_Click(object s, RoutedEventArgs e) => Dialogues.Redemarrer();
}
