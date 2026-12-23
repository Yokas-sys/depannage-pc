using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class NettoyagePage : UserControl
{
    public NettoyagePage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await MesurerAsync();
    }

    private async Task MesurerAsync(string? resultat = null)
    {
        Activer(false);
        Statut.Text = "Calcul de l'espace récupérable...";
        try
        {
            var categories = await Task.Run(Nettoyage.Mesurer);
            Liste.ItemsSource = categories;
            Statut.Text = resultat ?? (categories.Count == 0 ? "Rien à nettoyer sur ce PC."
                : $"{Nettoyage.Taille(categories.Sum(c => c.Octets))} trouvés, dont {Nettoyage.Taille(categories.Where(c => c.Selectionne).Sum(c => c.Octets))} cochés automatiquement car sans risque.");
        }
        catch (Exception ex)
        {
            Statut.Text = "Lecture impossible : " + ex.Message;
            Journal.Ecrire("Nettoyage, mesure : " + ex);
        }
        finally { Activer(true); }
    }

    private void Activer(bool actif) => BoutonNettoyer.IsEnabled = BoutonMesurer.IsEnabled = Liste.IsEnabled = actif;

    private async void Nettoyer_Click(object s, RoutedEventArgs e)
    {
        var choix = (Liste.ItemsSource as IEnumerable<CategorieNettoyage> ?? Enumerable.Empty<CategorieNettoyage>()).Where(c => c.Selectionne).ToList();
        if (choix.Count == 0) { MessageBox.Show("Cochez au moins une ligne."); return; }
        if (MessageBox.Show("Supprimer définitivement :\n\n" + string.Join("\n", choix.Select(c => $"• {c.Nom} ({c.TailleTexte})")) + "\n\nCes fichiers ne pourront pas être récupérés.",
                "Confirmer le nettoyage", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;

        Activer(false);
        Statut.Text = "Nettoyage en cours...";
        long libere = 0;
        var erreurs = new List<string>();
        var lance = await Operations.EssayerAsync(() => Task.Run(() =>
        {
            foreach (var c in choix)
            {
                try { libere += Nettoyage.Nettoyer(c); }
                catch (Exception ex)
                {
                    erreurs.Add($"{c.Nom} : {ex.Message}");
                    Journal.Ecrire($"Nettoyage, {c.Nom} : {ex}");
                }
            }
        }));
        if (libere > 0) Parcours.Noter($"Fichiers inutiles supprimés : {Nettoyage.Taille(libere)} libérés");
        await MesurerAsync(!lance ? Operations.MessageOccupe
            : $"{Nettoyage.Taille(libere)} libérés. Les fichiers encore utilisés par un programme ont été conservés." +
              (erreurs.Count > 0 ? "\nÀ relancer : " + string.Join(" ; ", erreurs) : ""));
    }

    private async void Mesurer_Click(object s, RoutedEventArgs e) => await MesurerAsync();
    private void Stockage_Click(object s, RoutedEventArgs e) => Liens.Ouvrir("ms-settings:storagesense");
}
