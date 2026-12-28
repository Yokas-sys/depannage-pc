using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;
using Microsoft.Win32;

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

    /// <summary>Affiche ou masque l'avertissement commun au diagnostic et au parcours.</summary>
    public static void AvertirTechnicien(Border panneau, TextBlock titre, TextBlock texte, IReadOnlyCollection<string> raisons)
    {
        (titre.Text, texte.Text) = (AvisTechnicien.Titre, AvisTechnicien.Rediger(raisons) ?? "");
        panneau.Visibility = raisons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Enregistre une page web à l'endroit choisi, puis l'ouvre. Renvoie la phrase à afficher.</summary>
    public static async Task<string> EnregistrerPageAsync(string titre, string nom, string html)
    {
        var dialogue = new SaveFileDialog
        {
            Title = titre, Filter = "Page web (*.html)|*.html", FileName = $"{nom} {Environment.MachineName} {DateTime.Now:yyyy-MM-dd}.html",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        if (dialogue.ShowDialog() != true) return $"{nom} non enregistré.";
        await File.WriteAllTextAsync(dialogue.FileName, html, Encoding.UTF8);
        Liens.Ouvrir(dialogue.FileName);
        return $"{nom} enregistré : {dialogue.FileName}\nPour l'imprimer ou créer un PDF, utilisez Ctrl + P dans la page ouverte.";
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
