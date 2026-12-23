using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class RegistrePage : UserControl
{
    public RegistrePage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await ChercherAsync();
    }

    private IReadOnlyList<ResteRegistre> Restes => Liste.ItemsSource as IReadOnlyList<ResteRegistre> ?? [];

    private async Task ChercherAsync(string? resultat = null)
    {
        Activer(false);
        Statut.Text = "Recherche des restes de logiciels...";
        try
        {
            var restes = await Task.Run(RestesRegistre.Chercher);
            Liste.ItemsSource = restes;
            Statut.Text = resultat ?? Resumer(restes.Count);
        }
        catch (Exception ex)
        {
            Liste.ItemsSource = null;
            Statut.Text = "Lecture impossible : " + ex.Message;
            Journal.Ecrire("Registre, recherche : " + ex);
        }
        finally { Activer(true); }
    }

    internal static string Resumer(int nombre) => nombre switch
    {
        0 => "Aucun reste de logiciel : le registre n'a pas besoin de nettoyage.",
        1 => "Un reste de logiciel trouvé.",
        _ => $"{nombre} restes de logiciels trouvés.",
    };

    private void Activer(bool actif)
    {
        BoutonChercher.IsEnabled = Liste.IsEnabled = actif;
        BoutonRetirer.IsEnabled = actif && Restes.Count > 0;
    }

    private async void Chercher_Click(object s, RoutedEventArgs e) => await ChercherAsync();

    private async void Retirer_Click(object s, RoutedEventArgs e)
    {
        var choix = Restes.Where(r => r.Selectionne).ToList();
        if (choix.Count == 0) { MessageBox.Show("Cochez au moins une ligne."); return; }
        if (MessageBox.Show($"Retirer {(choix.Count == 1 ? "cette entrée" : $"ces {choix.Count} entrées")} du registre ?\n\n" + string.Join("\n", choix.Take(12).Select(r => "• " + r.Nom)) + (choix.Count > 12 ? "\n…" : "") +
                            "\n\nUne sauvegarde est conservée : ce retrait pourra être annulé depuis l'Historique.",
                "Nettoyer le registre", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        Activer(false);
        Statut.Text = "Retrait en cours...";
        var erreurs = new List<string>();
        var lance = await Operations.EssayerAsync(async () =>
        {
            var groupe = "registre:" + Guid.NewGuid().ToString("N")[..8];
            foreach (var r in choix)
            {
                try { await RestesRegistre.RetirerAsync(r, groupe); }
                catch (Exception ex)
                {
                    erreurs.Add($"{r.Nom} : {ex.Message}");
                    Journal.Ecrire($"Registre, {r.Emplacement} : {ex}");
                }
            }
        });
        var retires = choix.Count - erreurs.Count;
        if (lance && retires > 0) Parcours.Noter($"Restes de logiciels retirés du registre : {retires}");
        await ChercherAsync(!lance ? Operations.MessageOccupe
            : $"{retires} entrée(s) retirée(s), annulable(s) depuis l'Historique." + (erreurs.Count > 0 ? "\nNon retirées : " + string.Join(" ; ", erreurs) : ""));
    }
}
