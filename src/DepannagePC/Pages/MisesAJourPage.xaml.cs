using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class MisesAJourPage : UserControl
{
    private List<LigneInstallation> _lignes = new();
    private bool _occupe, _arreter;

    public MisesAJourPage()
    {
        InitializeComponent();
        // Une seule recherche automatique : revenir sur l'écran ne doit pas effacer les résultats affichés.
        RoutedEventHandler? premier = null;
        Loaded += premier = async (_, _) => { Loaded -= premier; await ChercherAsync(); };
    }

    // ---------- Recherche ----------

    private async void Chercher_Click(object s, RoutedEventArgs e) => await ChercherAsync();

    /// <summary>Windows et les logiciels sont cherchés en même temps ; l'échec de l'un n'empêche pas l'autre.</summary>
    private async Task ChercherAsync()
    {
        if (_occupe) return;
        Occuper(true, "Recherche des mises à jour. Cela peut prendre une à deux minutes...");
        Liste.ItemsSource = _lignes = new();
        var notes = new List<string>();
        try
        {
            var windows = EssayerAsync("Windows", MisesAJourWindows.ChercherAsync, notes);
            var logiciels = EssayerAsync("Logiciels", Winget.ListerMisesAJourAsync, notes);
            await Task.WhenAll(windows, logiciels);

            foreach (var version in windows.Result.Where(m => m.NouvelleVersion))
                notes.Add($"{version.Titre} est disponible : installez-la depuis Windows Update.");
            _lignes = windows.Result.Where(m => !m.NouvelleVersion).OrderBy(m => m.Facultative).Select(LigneInstallation.De)
                .Concat(logiciels.Result.Select(LigneInstallation.De)).ToList();
            Liste.ItemsSource = _lignes;
            if (await Task.Run(MisesAJourWindows.RedemarrageEnAttente))
            {
                notes.Add("Windows attend un redémarrage pour terminer une mise à jour précédente.");
                BoutonRedemarrer.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Recherche de mises à jour : " + ex);
            notes.Add(ex.Message);
        }
        Occuper(false, Resumer(_lignes.Count, notes));
    }

    internal static string Resumer(int nombre, IReadOnlyCollection<string> notes)
    {
        // « Tout est à jour » serait faux si une des deux recherches a échoué ou s'il reste une remarque.
        var debut = nombre switch { 0 => notes.Count == 0 ? "Windows et les logiciels sont à jour." : "", 1 => "Une mise à jour disponible.", _ => $"{nombre} mises à jour disponibles." };
        return string.Join("\n", notes.Prepend(debut).Where(t => t.Length > 0));
    }

    private static async Task<List<T>> EssayerAsync<T>(string origine, Func<Task<List<T>>> chercher, List<string> notes)
    {
        try { return await chercher(); }
        catch (Exception ex)
        {
            Journal.Ecrire($"Recherche de mises à jour ({origine}) : {ex}");
            notes.Add($"{origine} : {ex.Message}");
            return new();
        }
    }

    // ---------- Installation ----------

    private async void Installer_Click(object s, RoutedEventArgs e)
    {
        var choix = _lignes.Where(l => l is { Selectionne: true, Installee: false }).ToList();
        if (choix.Count == 0) { Statut.Text = "Cochez au moins une mise à jour."; return; }
        if (MessageBox.Show($"Installer {(choix.Count == 1 ? "cette mise à jour" : $"ces {choix.Count} mises à jour")} ?\n\n" +
                            "Enregistrez les documents ouverts et fermez les logiciels concernés : certains installeurs les ferment eux-mêmes. " +
                            "L'opération peut durer de quelques minutes à plus d'une heure. Laissez le PC allumé et branché.",
                "Installer les mises à jour", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;

        Occuper(true, "Création du point de restauration...");
        var message = "";
        try
        {
            if (!await Operations.EssayerAsync(async () => message = await InstallerAsync(choix))) message = Operations.MessageOccupe;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Installation des mises à jour : " + ex);
            message = "L'installation s'est arrêtée : " + ex.Message;
        }
        Occuper(false, message);
    }

    private async Task<string> InstallerAsync(List<LigneInstallation> choix)
    {
        if (!await Dialogues.PointRestaurationAsync("mises à jour")) return "Installation abandonnée. Aucun changement n'a été effectué.";
        _arreter = false;
        BoutonArreter.IsEnabled = true;
        BoutonArreter.Visibility = Visibility.Visible;
        try
        {
            var redemarrer = await LigneInstallation.InstallerToutAsync(choix, "Mise à jour", t => Statut.Text = t, () => _arreter);
            if (redemarrer) BoutonRedemarrer.Visibility = Visibility.Visible;
            return Conclure(choix.Count(l => l.Installee), choix.Count, _arreter, redemarrer);
        }
        finally { BoutonArreter.Visibility = Visibility.Collapsed; }
    }

    internal static string Conclure(int installees, int demandees, bool arrete, bool redemarrer) =>
        (installees == demandees ? "Toutes les mises à jour choisies sont installées."
            : arrete ? $"Arrêt demandé : {installees} mise(s) à jour installée(s) sur {demandees}."
            : $"{installees} mise(s) à jour installée(s) sur {demandees}. La raison de chaque échec est indiquée dans la liste.") +
        (redemarrer ? " Redémarrez le PC pour terminer." : "");

    private void Arreter_Click(object s, RoutedEventArgs e)
    {
        _arreter = true;
        BoutonArreter.IsEnabled = false;
        Statut.Text += "\nArrêt demandé : la mise à jour en cours se termine.";
    }

    private void Occuper(bool occupe, string message)
    {
        _occupe = occupe;
        BoutonChercher.IsEnabled = Liste.IsEnabled = !occupe;
        BoutonInstaller.IsEnabled = !occupe && _lignes.Any(l => !l.Installee);
        Progression.Visibility = occupe ? Visibility.Visible : Visibility.Collapsed;
        Statut.Text = message;
    }

    private void WindowsUpdate_Click(object s, RoutedEventArgs e) => Liens.Ouvrir("ms-settings:windowsupdate");
    private void Redemarrer_Click(object s, RoutedEventArgs e) => Dialogues.Redemarrer();
}
