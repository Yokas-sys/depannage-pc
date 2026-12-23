using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;
using Microsoft.Win32;

namespace DepannagePC.Pages;

public partial class BilanPage : UserControl, IDisposable
{
    /// <summary>Le parcours affiché : la saisie ne doit jamais être recopiée dans le suivant.</summary>
    private SuiviParcours? _suivi;

    public BilanPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Afficher();
        // Quitter l'écran conserve la saisie, y compris pour après un redémarrage.
        Unloaded += (_, _) => Retenir();
    }

    internal void Afficher()
    {
        var c = _suivi = Parcours.Courant;
        Absent.Visibility = c is null ? Visibility.Visible : Visibility.Collapsed;
        Panneau.Visibility = c is null ? Visibility.Collapsed : Visibility.Visible;
        if (c is null) return;
        Probleme.Text = c.Probleme.Length > 0 ? $"« {c.Probleme} » : ce problème est-il résolu ?" : "Le PC fonctionne-t-il comme l'utilisateur le souhaite ?";
        (Resolu.IsChecked, Partiel.IsChecked, Persiste.IsChecked) =
            (c.Resultat == Resultat.Resolu, c.Resultat == Resultat.Partiel, c.Resultat == Resultat.Persiste);
        AfficherPistes();
        (Remarques.Text, Intervenant.Text) = (c.Remarques, c.Intervenant);
    }

    private Resultat Choix => Resolu.IsChecked == true ? Resultat.Resolu : Partiel.IsChecked == true ? Resultat.Partiel
        : Persiste.IsChecked == true ? Resultat.Persiste : Resultat.NonVerifie;

    private void Resultat_Checked(object s, RoutedEventArgs e) => AfficherPistes();

    private void AfficherPistes() => Pistes.Visibility = Choix is Resultat.Partiel or Resultat.Persiste ? Visibility.Visible : Visibility.Collapsed;

    private void Retenir()
    {
        if (_suivi is not { } c || c != Parcours.Courant) return;
        (c.Resultat, c.Remarques, c.Intervenant) = (Choix, Remarques.Text.Trim(), Intervenant.Text.Trim());
        try { Parcours.Enregistrer(); }
        catch (Exception ex) { Journal.Ecrire("Bilan non enregistré : " + ex.Message); }
    }

    /// <summary>Appelé à la fermeture de l'application, quand cet écran est encore ouvert.</summary>
    public void Dispose() => Retenir();

    // ---------- Création ----------

    private async void Creer_Click(object s, RoutedEventArgs e)
    {
        if (Parcours.Courant is not { } c) return;
        if (Choix == Resultat.NonVerifie) { Statut.Text = "Indiquez d'abord si le problème est résolu."; return; }
        Retenir();
        BoutonCreer.IsEnabled = false;
        try
        {
            var diagnostic = await VerifierAsync();
            var bilan = Bilan.EnHtml(Bilan.Rassembler(c, Historique.Lire(), diagnostic));
            var dialogue = new SaveFileDialog
            {
                Title = "Enregistrer le bilan", Filter = "Page web (*.html)|*.html", FileName = $"Bilan {Environment.MachineName} {DateTime.Now:yyyy-MM-dd}.html",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            };
            if (dialogue.ShowDialog() != true) { Statut.Text = "Bilan non enregistré."; return; }
            await File.WriteAllTextAsync(dialogue.FileName, bilan, Encoding.UTF8);
            Liens.Ouvrir(dialogue.FileName);
            Statut.Text = $"Bilan enregistré : {dialogue.FileName}\nPour l'imprimer ou créer un PDF, utilisez Ctrl + P dans la page ouverte.";
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Bilan : " + ex);
            Statut.Text = "Le bilan n'a pas pu être créé : " + ex.Message;
        }
        finally { BoutonCreer.IsEnabled = true; }
    }

    private async Task<List<ResultatDiagnostic>?> VerifierAsync()
    {
        try { return await Diagnostic.LancerAsync(new Progress<string>(t => { if (!BoutonCreer.IsEnabled) Statut.Text = "Vérification finale. " + t; })); }
        catch (Exception ex)
        {
            Journal.Ecrire("Vérification finale : " + ex);
            return null;
        }
    }

    // ---------- Pistes ----------

    private void Diagnostic_Click(object s, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.Naviguer("diagnostic");

    private void Memoire_Click(object s, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "MdSched.exe")) { UseShellExecute = false })?.Dispose(); }
        catch (Exception ex) { Statut.Text = "L'outil de test de la mémoire ne s'est pas ouvert : " + ex.Message; }
    }
}
