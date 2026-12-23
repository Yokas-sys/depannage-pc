using System.Windows;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Questions posées à l'identique par plusieurs écrans.</summary>
internal static class Dialogues
{
    /// <summary>Demande confirmation, puis redémarre le PC.</summary>
    public static void Redemarrer()
    {
        if (Operations.EnCours) { MessageBox.Show(Operations.MessageOccupe); return; }
        var suite = Parcours.Courant is null ? "" : "\n\nAprès le redémarrage, ouvrez de nouveau DépannagePC : le parcours reprendra là où il s'est arrêté.";
        if (MessageBox.Show("Enregistrez et fermez les documents ouverts, puis validez." + suite,
                "Redémarrer le PC", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        try { Redemarrage.Lancer(); }
        catch (Exception ex) { MessageBox.Show("Redémarrez le PC depuis le menu Démarrer.\n\n" + ex.Message, "Redémarrage"); }
    }

    /// <summary>
    /// Crée un point de restauration. S'il échoue, l'utilisateur choisit de continuer ou non.
    /// À appeler à l'intérieur de <see cref="Operations.EssayerAsync"/>.
    /// </summary>
    public static async Task<bool> PointRestaurationAsync(string avantQuoi)
    {
        var (ok, message) = await Securite.CreerPointRestaurationAsync("DépannagePC - avant " + avantQuoi);
        return ok || MessageBox.Show(message + "\n\nContinuer malgré tout ?", "Point de restauration",
            MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }
}
