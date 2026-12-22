using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class RepairPage : UserControl
{
    private CancellationTokenSource? _annulation;
    private int _debutDerniereLigne = -1;
    private int _longueur;
    private bool _derniereEstProgression;

    private static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
    private static string Dism => Path.Combine(System32, "dism.exe");
    private static string Sfc => Path.Combine(System32, "sfc.exe");

    public RepairPage() => InitializeComponent();

    /// <summary>
    /// <paramref name="Interruptible"/> = faux pour les étapes qui réparent : couper DISM en pleine
    /// écriture peut laisser la réserve de composants dans un état pire qu'avant.
    /// </summary>
    private record Etape(string Titre, string Fichier, string Arguments, Encoding Encodage, bool Interruptible);

    private static Etape EtapeDism(string titre, string option, bool interruptible) =>
        new(titre, Dism, $"/Online /Cleanup-Image /{option}", ExecuteurCommande.EncodageOem, interruptible);

    // SFC écrit en UTF-16 quand sa sortie est redirigée. L'arrêter ne stoppe pas la réparation
    // menée par Windows en coulisses : on ne propose donc pas de l'annuler.
    private static Etape EtapeSfc() => new("SFC /scannow", Sfc, "/scannow", Encoding.Unicode, false);

    private void CheckHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM CheckHealth", "CheckHealth", true));
    private void ScanHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM ScanHealth", "ScanHealth", true));
    private void RestoreHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM RestoreHealth", "RestoreHealth", false));
    private void Sfc_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeSfc());
    private void Composants_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM StartComponentCleanup", "StartComponentCleanup", false));

    private void ToutReparer_Click(object s, RoutedEventArgs e) => _ = LancerAsync(
        EtapeDism("DISM CheckHealth", "CheckHealth", true),
        EtapeDism("DISM RestoreHealth", "RestoreHealth", false),
        EtapeSfc());

    private void Annuler_Click(object s, RoutedEventArgs e) => _annulation?.Cancel();

    /// <summary>DISM ne supporte pas d'être lancé deux fois : pas de réparation pendant une optimisation, ni l'inverse.</summary>
    private async Task LancerAsync(params Etape[] etapes)
    {
        if (!await Operations.EssayerAsync(() => ExecuterEtapesAsync(etapes))) MessageBox.Show(Operations.MessageOccupe);
    }

    private async Task ExecuterEtapesAsync(Etape[] etapes)
    {
        _annulation = new CancellationTokenSource();
        Boutons.IsEnabled = false;
        BoutonAnnuler.IsEnabled = true;
        Sortie.Clear();
        _longueur = 0;
        _debutDerniereLigne = -1;

        var echecs = new List<string>();
        try
        {
            for (var i = 0; i < etapes.Length; i++)
            {
                var etape = etapes[i];
                Statut.Text = $"Étape {i + 1}/{etapes.Length} : {etape.Titre} en cours..." +
                              (etape.Interruptible ? "" : " Cette étape répare Windows : elle ne peut pas être interrompue. Laissez le PC allumé.");
                BoutonAnnuler.IsEnabled = etape.Interruptible;
                Ajouter($"===== {etape.Titre} =====");
                var code = await ExecuteurCommande.ExecuterAsync(etape.Fichier, etape.Arguments, etape.Encodage,
                    ligne => Dispatcher.BeginInvoke(() => Ajouter(ligne)), _annulation.Token);
                Ajouter($"----- Terminé (code {code}) -----");
                Ajouter("");
                // DISM renvoie 0 (réussi) ou 3010 (redémarrage nécessaire). SFC ne documente pas ses codes : son texte fait foi.
                if (etape.Fichier == Dism && code is not (0 or 3010)) echecs.Add($"{etape.Titre} (code {code})");
                if (_annulation.IsCancellationRequested) { Statut.Text = "Annulé."; return; }
            }
            Statut.Text = echecs.Count > 0
                ? $"Terminé, mais une étape a échoué : {string.Join(", ", echecs)}. Vérifiez la connexion Internet, redémarrez le PC, puis relancez « Tout réparer »."
                : "Terminé. Consultez le résultat ci-dessous et redémarrez le PC si des réparations ont été effectuées.";
        }
        catch (Exception ex)
        {
            Ajouter("ERREUR : " + ex.Message);
            Statut.Text = "Erreur.";
            Journal.Ecrire("Erreur réparation : " + ex);
        }
        finally
        {
            SauvegarderSortie();
            _annulation.Dispose();
            _annulation = null;
            Boutons.IsEnabled = true;
            BoutonAnnuler.IsEnabled = false;
        }
    }

    /// <summary>Ajoute une ligne ; les lignes de progression (« 45 % ») remplacent la précédente.</summary>
    private void Ajouter(string ligne)
    {
        var estProgression = ligne.Contains('%') && ligne.Length < 120;
        if (estProgression && _derniereEstProgression && _debutDerniereLigne >= 0)
        {
            // Remplace la seule dernière ligne : réécrire tout le texte fait clignoter et ralentir l'écran.
            Sortie.Select(_debutDerniereLigne, _longueur - _debutDerniereLigne);
            Sortie.SelectedText = "";
            _longueur = _debutDerniereLigne;
        }
        _debutDerniereLigne = _longueur;
        _derniereEstProgression = estProgression;
        Sortie.AppendText(ligne + Environment.NewLine);
        _longueur += ligne.Length + Environment.NewLine.Length;
        Sortie.ScrollToEnd();
    }

    private void SauvegarderSortie()
    {
        try
        {
            var fichier = Path.Combine(Journal.Dossier, $"{Environment.MachineName}_reparation_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");
            File.WriteAllText(fichier, Sortie.Text);
            Journal.Ecrire("Sortie de réparation enregistrée : " + fichier);
        }
        catch { }
    }
}
