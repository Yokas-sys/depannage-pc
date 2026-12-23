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
    /// <paramref name="Note"/> : ce que retient le bilan ; null pour une simple vérification.
    /// </summary>
    private record Etape(string Titre, string Fichier, string Arguments, Encoding Encodage, bool Interruptible, string? Note = null);

    private static Etape EtapeDism(string titre, string option, bool interruptible, string? note = null) =>
        new(titre, Dism, $"/Online /Cleanup-Image /{option}", ExecuteurCommande.EncodageOem, interruptible, note);

    private static Etape EtapeReparerImage() => EtapeDism("DISM RestoreHealth", "RestoreHealth", false, "Image de Windows réparée (DISM)");

    // SFC écrit en UTF-16 quand sa sortie est redirigée. L'arrêter ne stoppe pas la réparation
    // menée par Windows en coulisses : on ne propose donc pas de l'annuler.
    private static Etape EtapeSfc() => new("SFC /scannow", Sfc, "/scannow", Encoding.Unicode, false, "Fichiers de Windows vérifiés et réparés si nécessaire (SFC)");

    private void CheckHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM CheckHealth", "CheckHealth", true));
    private void ScanHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM ScanHealth", "ScanHealth", true));
    private void RestoreHealth_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeReparerImage());
    private void Sfc_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeSfc());
    private void Composants_Click(object s, RoutedEventArgs e) => _ = LancerAsync(EtapeDism("DISM StartComponentCleanup", "StartComponentCleanup", false, "Anciens composants de Windows supprimés"));

    private void ToutReparer_Click(object s, RoutedEventArgs e) => _ = LancerAsync(
        EtapeDism("DISM CheckHealth", "CheckHealth", true),
        EtapeReparerImage(),
        EtapeSfc());

    private void Annuler_Click(object s, RoutedEventArgs e) => _annulation?.Cancel();

    // ---------- Mises à jour et protection ----------

    private async void WindowsUpdate_Click(object s, RoutedEventArgs e)
    {
        var blocages = await Task.Run(ReparationWindowsUpdate.ListerBlocages);
        if (Confirmer("Réparer Windows Update",
                (blocages.Count > 0 ? "Blocages détectés, qui seront levés :\n- " + string.Join("\n- ", blocages) + "\n\n" : "") +
                "Les dossiers de travail de Windows Update sont remis à zéro. Les mises à jour déjà installées sont conservées, mais leur liste affichée par Windows est vidée.\n\nDurée : 2 à 5 minutes."))
            _ = LancerAsync("Réparation de Windows Update", ReparationWindowsUpdate.ReparerAsync, "Windows Update réparé et vérifié");
    }

    private void Defender_Click(object s, RoutedEventArgs e)
    {
        if (Confirmer("Réparer Defender", "L'antivirus de Windows est réactivé et ses définitions de virus sont téléchargées de nouveau.\n\n" +
                "Si un réglage bloque Defender, il est retiré définitivement : l'annuler désactiverait la protection du PC.\n\nDurée : 2 à 5 minutes."))
            _ = LancerAsync("Réparation de Defender", ReparationDefender.ReparerAsync, "Antivirus de Windows (Defender) réparé et vérifié");
    }

    private static bool Confirmer(string titre, string texte) =>
        MessageBox.Show(texte, titre, MessageBoxButton.OKCancel, MessageBoxImage.Information) == MessageBoxResult.OK;

    // ---------- Exécution ----------

    private Task LancerAsync(params Etape[] etapes) => ExecuterAsync(() => ExecuterEtapesAsync(etapes));

    private Task LancerAsync(string titre, Func<Action<string>, Task<string>> reparer, string note) => ExecuterAsync(async () =>
    {
        Statut.Text = titre + " en cours. Laissez le PC allumé.";
        Ajouter($"===== {titre} =====");
        var bilan = await reparer(DireDepuisUnAutreFil);
        Parcours.Noter(note);
        return bilan;
    });

    /// <summary>
    /// Une réparation à la fois, jamais pendant une optimisation : DISM ne supporte pas d'être lancé deux fois.
    /// <paramref name="reparation"/> renvoie le bilan à afficher.
    /// </summary>
    private async Task ExecuterAsync(Func<Task<string>> reparation)
    {
        if (!await Operations.EssayerAsync(async () =>
            {
                _annulation = new CancellationTokenSource();
                Boutons.IsEnabled = false;
                Sortie.Clear();
                _longueur = 0;
                _debutDerniereLigne = -1;
                try { Statut.Text = await reparation(); }
                catch (Exception ex)
                {
                    Ajouter("ERREUR : " + ex.Message);
                    Statut.Text = "La réparation n'a pas abouti. " + ex.Message;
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
            })) MessageBox.Show(Operations.MessageOccupe);
    }

    private async Task<string> ExecuterEtapesAsync(Etape[] etapes)
    {
        var annulation = _annulation!.Token;
        var echecs = new List<string>();
        for (var i = 0; i < etapes.Length; i++)
        {
            var etape = etapes[i];
            Statut.Text = $"Étape {i + 1}/{etapes.Length} : {etape.Titre} en cours..." +
                          (etape.Interruptible ? "" : " Cette étape répare Windows : elle ne peut pas être interrompue. Laissez le PC allumé.");
            BoutonAnnuler.IsEnabled = etape.Interruptible;
            Ajouter($"===== {etape.Titre} =====");
            var code = await ExecuteurCommande.ExecuterAsync(etape.Fichier, etape.Arguments, etape.Encodage, DireDepuisUnAutreFil, annulation);
            Ajouter($"----- Terminé (code {code}) -----");
            Ajouter("");
            if (annulation.IsCancellationRequested) return "Annulé.";
            // DISM renvoie 0 (réussi) ou 3010 (redémarrage nécessaire). SFC ne documente pas ses codes : son texte fait foi.
            var reussi = code is 0 or 3010;
            if (etape.Fichier == Dism && !reussi) echecs.Add($"{etape.Titre} (code {code})");
            if (reussi && etape.Note is not null) Parcours.Noter(etape.Note);
        }
        return echecs.Count > 0
            ? $"Terminé, mais une étape a échoué : {string.Join(", ", echecs)}. Vérifiez la connexion Internet, redémarrez le PC, puis relancez « Tout réparer »."
            : "Terminé. Consultez le résultat ci-dessous et redémarrez le PC si des réparations ont été effectuées.";
    }

    private void DireDepuisUnAutreFil(string ligne) => Dispatcher.BeginInvoke(() => Ajouter(ligne));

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
