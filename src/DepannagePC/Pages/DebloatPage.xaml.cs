using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class DebloatPage : UserControl
{
    private List<Reglage> _reglages = new();
    private List<AppliInstallee> _applis = new();
    private bool _charge;

    public DebloatPage()
    {
        InitializeComponent();
        foreach (var p in Debloat.Profils)
        {
            var bouton = new Button { Content = "Profil " + p.Nom, Tag = p, Background = new SolidColorBrush(Color.FromRgb(0x4B, 0x55, 0x63)), ToolTip = p.Description };
            bouton.Click += (_, _) => ChoisirProfil(p);
            BarreProfils.Children.Add(bouton);
        }
        var aucun = new Button { Content = "Tout décocher", Background = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51)) };
        aucun.Click += (_, _) => ChoisirRang(-1, "Aucun profil choisi. Tu peux aussi cocher les lignes une par une.");
        BarreProfils.Children.Add(aucun);
        Loaded += async (_, _) => { if (!_charge) await ChargerAsync(); };
    }

    private async Task ChargerAsync()
    {
        _charge = true;
        _reglages = Debloat.ListerReglages();
        GrilleReglages.ItemsSource = _reglages;
        Statut.Text = "Recherche des applis installées...";
        try { _applis = await Debloat.ListerApplisInstalleesAsync(); }
        catch (Exception ex) { _applis = new(); Journal.Ecrire("Liste des applis : " + ex.Message); }
        GrilleApplis.ItemsSource = _applis;
        MettreAJourStatut();
    }

    private void MettreAJourStatut()
    {
        OngletReglages.Header = $"Réglages ({_reglages.Count(r => r.Selectionne)} cochés)";
        OngletApplis.Header = $"Applis préinstallées ({_applis.Count(a => a.Selectionne)} cochées sur {_applis.Count})";
        Statut.Text = $"{_reglages.Count(r => r.DejaApplique)} réglage(s) déjà en place sur ce PC. Source : {Debloat.Source}";
    }

    private void ChoisirProfil(Profil p)
    {
        ChoisirRang(Debloat.RangProfil(p.Id), $"Profil {p.Nom} : {p.Description}");
        foreach (Button b in BarreProfils.Children.OfType<Button>())
            b.Background = new SolidColorBrush(b.Tag == p ? Color.FromRgb(0x3B, 0x82, 0xF6) : Color.FromRgb(0x4B, 0x55, 0x63));
    }

    /// <summary>Les profils sont cumulatifs : Recommandé contient Minimum, Agressif contient Recommandé, etc.</summary>
    private void ChoisirRang(int rang, string description)
    {
        foreach (var r in _reglages) r.Selectionne = !r.DejaApplique && r.Rang <= rang;
        foreach (var a in _applis) a.Selectionne = a.Rang <= rang;
        GrilleReglages.Items.Refresh();
        GrilleApplis.Items.Refresh();
        DescriptionProfil.Text = description;
        MettreAJourStatut();
    }

    private async void Appliquer_Click(object s, RoutedEventArgs e)
    {
        GrilleReglages.CommitEdit(DataGridEditingUnit.Row, true);
        GrilleApplis.CommitEdit(DataGridEditingUnit.Row, true);
        var reglages = _reglages.Where(r => r.Selectionne && !r.DejaApplique).ToList();
        var applis = _applis.Where(a => a.Selectionne).ToList();
        if (reglages.Count == 0 && applis.Count == 0) { MessageBox.Show("Choisis un profil ou coche au moins une ligne."); return; }

        var aLire = reglages.Where(r => r.Risque != "Faible")
            .Select(r => $"• {r.Nom} : {r.CeQueCaChange}").ToList();
        var texte = $"{reglages.Count} réglage(s) et {applis.Count} appli(s) à retirer." +
                    (aLire.Count > 0 ? "\n\nÀ lire avant de valider :\n" + string.Join("\n", aLire) : "") +
                    "\n\nUn point de restauration sera créé d'abord. Tout restera annulable depuis l'Historique.";
        if (MessageBox.Show(texte, "Confirmer", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        IsEnabled = false;
        try
        {
            Statut.Text = "Création du point de restauration...";
            var (ok, message) = await Securite.CreerPointRestaurationAsync("DépannagePC - avant optimisation");
            if (!ok && MessageBox.Show(message + "\n\nContinuer quand même ? Les changements resteront annulables depuis l'Historique.",
                    "Point de restauration", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            var erreurs = new List<string>();
            foreach (var r in reglages)
            {
                Statut.Text = "Réglage : " + r.Nom;
                try { await Task.Run(() => Debloat.Appliquer(r)); }
                catch (Exception ex) { erreurs.Add($"{r.Nom} : {ex.Message}"); }
            }
            foreach (var a in applis)
            {
                Statut.Text = "Retrait : " + a.Nom;
                try { await Debloat.RetirerAppliAsync(a); }
                catch (Exception ex) { erreurs.Add($"{a.Nom} : {ex.Message}"); }
            }
            _charge = false;
            await ChargerAsync();
            MessageBox.Show(erreurs.Count == 0
                    ? "Terminé. Redémarre le PC pour que tous les réglages soient pris en compte.\nEn cas de souci : Historique > Tout annuler."
                    : "Terminé, avec quelques erreurs :\n" + string.Join("\n", erreurs),
                "Optimisation");
        }
        finally { IsEnabled = true; }
    }
}
