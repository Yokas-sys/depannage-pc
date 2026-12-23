using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>
/// Enchaînement commun aux outils externes : téléchargement annulable, point de restauration, ouverture,
/// attente de la fermeture. Les messages vont dans <paramref name="statut"/>.
/// </summary>
internal sealed class LanceurOutil(TextBlock statut, Button annuler)
{
    private CancellationTokenSource? _telechargement;

    public void Annuler() => _telechargement?.Cancel();

    /// <summary>Phrase à ajouter à la confirmation quand l'outil n'est pas encore sur le PC.</summary>
    public static string AvisTelechargement(OutilPortable outil) =>
        outil.EstPret ? "" : $"\n\n{outil.Nom} va être téléchargé ({outil.TailleMo} Mo). Il n'est pas installé sur le PC et il est effacé à la fin du parcours.";

    /// <summary>
    /// Vrai quand l'outil a été ouvert puis fermé ; faux sinon, la raison étant alors affichée.
    /// <paramref name="repli"/> : ce que l'utilisateur peut faire si l'outil ne s'ouvre pas.
    /// </summary>
    public async Task<bool> UtiliserAsync(OutilPortable outil, string avantQuoi, string pendant, string repli)
    {
        try
        {
            await TelechargerAsync(outil);
            var continuer = false;
            if (!await Operations.EssayerAsync(async () =>
                {
                    statut.Text = "Création du point de restauration...";
                    continuer = await Dialogues.PointRestaurationAsync(avantQuoi);
                }))
            {
                statut.Text = Operations.MessageOccupe;
                return false;
            }
            if (!continuer)
            {
                statut.Text = "Opération abandonnée. Aucun changement n'a été effectué.";
                return false;
            }
            statut.Text = $"{outil.Nom} est ouvert. {pendant}";
            using var processus = outil.Ouvrir();
            await processus.WaitForExitAsync();
            return true;
        }
        catch (OperationCanceledException) { statut.Text = "Téléchargement annulé. Aucun changement n'a été effectué."; }
        catch (TelechargementRefuseException ex)
        {
            // Le choix du site est respecté : c'est à l'utilisateur de télécharger l'outil lui-même.
            Journal.Ecrire($"{outil.Nom} : {ex.Message}");
            statut.Text = $"{ex.Message} {repli}";
            if (MessageBox.Show($"{ex.Message}\n\nOuvrir la page officielle de {outil.Nom} pour télécharger la version portable vous-même ? Créez un point de restauration avant de l'utiliser, puis cliquez ici sur « Actualiser ».",
                    outil.Nom, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Liens.Ouvrir(outil.Site);
        }
        catch (Exception ex)
        {
            Journal.Ecrire($"{outil.Nom} : {ex}");
            statut.Text = $"{outil.Nom} n'a pas pu s'ouvrir : {ex.Message} {repli}";
        }
        return false;
    }

    /// <summary>Le téléchargement ne modifie rien : il n'occupe pas le verrou des opérations.</summary>
    private async Task TelechargerAsync(OutilPortable outil)
    {
        using var jeton = _telechargement = new CancellationTokenSource();
        annuler.Visibility = outil.EstPret ? Visibility.Collapsed : Visibility.Visible;
        try { await outil.PreparerAsync(new Progress<double>(p => statut.Text = $"Téléchargement de {outil.Nom} : {p:0} %"), jeton.Token); }
        finally
        {
            annuler.Visibility = Visibility.Collapsed;
            _telechargement = null;
        }
    }
}
