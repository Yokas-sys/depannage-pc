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
    /// <summary>Sans ce message, une liste illisible passerait pour « aucune appli à retirer ».</summary>
    private string _erreurApplis = "";

    public DebloatPage()
    {
        InitializeComponent();
        foreach (var p in Debloat.Profils) CartesProfils.Children.Add(CreerCarte(p));
        Loaded += async (_, _) => { if (!_charge) await ChargerAsync(); };
    }

    private async Task ChargerAsync()
    {
        _charge = true;
        _erreurApplis = "";
        _reglages = await Task.Run(Debloat.ListerReglages);
        GrilleReglages.ItemsSource = _reglages;
        Statut.Text = "Recherche des applis installées...";
        try { _applis = await Debloat.ListerApplisInstalleesAsync(); }
        catch (Exception ex)
        {
            _applis = new();
            _erreurApplis = " La liste des applis n'a pas pu être lue : " + ex.Message + " Les réglages restent utilisables.";
            Journal.Ecrire("Liste des applis : " + ex.Message);
        }
        GrilleApplis.ItemsSource = _applis;
        MettreAJourStatut();
        if (Utilisateur.EstAutreCompte)
            Statut.Text += $"\nApplis : DépannagePC tourne avec le compte {Utilisateur.NomCompteExecution}, pas celui de {Utilisateur.Nom}. " +
                           "Le retrait d'applis est désactivé pour éviter une suppression impossible à annuler.";
    }

    private void MettreAJourStatut()
    {
        OngletReglages.Header = $"Réglages ({_reglages.Count(r => r.Selectionne)} cochés)";
        OngletApplis.Header = $"Applis préinstallées ({_applis.Count(a => a.Selectionne)} cochées sur {_applis.Count})";
        Statut.Text = $"{_reglages.Count(r => r.DejaApplique)} réglage(s) déjà en place sur ce PC. Source : {Debloat.Source}{_erreurApplis}";
    }

    private static readonly Brush BordActif = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));

    /// <summary>Carte cliquable qui explique le profil : pour qui, ce que ça fait, ce que tu remarqueras.</summary>
    private Border CreerCarte(Profil p)
    {
        TextBlock Ligne(string titre, string texte) => new()
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12,
            Inlines =
            {
                new System.Windows.Documents.Run(titre) { Foreground = (Brush)FindResource("TexteDiscret") },
                new System.Windows.Documents.Run(texte),
            }
        };
        var pile = new StackPanel();
        pile.Children.Add(new TextBlock { Text = p.Nom, FontSize = 16, FontWeight = FontWeights.SemiBold });
        pile.Children.Add(Ligne("Pour qui : ", p.PourQui));
        pile.Children.Add(Ligne("Ce que ça fait : ", p.CeQueCaFait));
        pile.Children.Add(Ligne("Ce que tu remarqueras : ", p.CeQueTuRemarqueras));
        var carte = new Border
        {
            Child = new ScrollViewer { Content = pile, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 210 },
            Background = (Brush)FindResource("FondPanneau"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand, Tag = p,
        };
        carte.MouseLeftButtonUp += (_, _) => ChoisirProfil(p);
        return carte;
    }

    private void ChoisirProfil(Profil p)
    {
        var r = _reglages.Count(x => x.Rang <= Debloat.RangProfil(p.Id) && !x.DejaApplique);
        var a = _applis.Count(x => x.Preinstallee && x.Rang <= Debloat.RangProfil(p.Id));
        var perso = _applis.Count(x => !x.Preinstallee && x.Rang <= Debloat.RangProfil(p.Id));
        ChoisirRang(Debloat.RangProfil(p.Id),
            $"Profil {p.Nom} choisi : {r} réglage(s) et {a} appli(s) cochés. Lis les lignes ci-dessous et décoche ce que tu veux garder." +
            (perso > 0 ? $" {perso} appli(s) que tu as installée(s) toi-même ne sont pas cochées : coche-les seulement si tu ne t'en sers pas." : ""));
        foreach (var c in CartesProfils.Children.OfType<Border>())
            c.BorderBrush = c.Tag == p ? BordActif : Brushes.Transparent;
    }

    private void Decocher_Click(object s, RoutedEventArgs e)
    {
        ChoisirRang(-1, "Clique sur un profil pour cocher ses réglages et ses applis. Tu peux ensuite décocher ce que tu veux garder.");
        foreach (var c in CartesProfils.Children.OfType<Border>()) c.BorderBrush = Brushes.Transparent;
    }

    /// <summary>Les profils sont cumulatifs : Recommandé contient Minimum, Agressif contient Recommandé, etc.</summary>
    private void ChoisirRang(int rang, string description)
    {
        foreach (var r in _reglages) r.Selectionne = !r.DejaApplique && r.Rang <= rang;
        // Une appli installée par l'utilisateur n'est jamais cochée d'office : il s'en sert peut-être.
        foreach (var a in _applis) a.Selectionne = a.Preinstallee && !Utilisateur.EstAutreCompte && a.Rang <= rang;
        DescriptionProfil.Text = description;
        MettreAJourStatut();
    }

    private async void Appliquer_Click(object s, RoutedEventArgs e)
    {
        GrilleReglages.CommitEdit(DataGridEditingUnit.Row, true);
        GrilleApplis.CommitEdit(DataGridEditingUnit.Row, true);
        var reglages = _reglages.Where(r => r.Selectionne && !r.DejaApplique).ToList();
        var applis = _applis.Where(a => a.Selectionne).ToList();
        if (applis.Count > 0 && Utilisateur.EstAutreCompte)
        {
            MessageBox.Show($"Le retrait d'applis est désactivé : DépannagePC tourne avec le compte {Utilisateur.NomCompteExecution}, " +
                            $"pas celui de {Utilisateur.Nom}. Les réglages seront appliqués, les applis restent.", "Applis");
            applis.Clear();
        }
        if (reglages.Count == 0 && applis.Count == 0) { MessageBox.Show("Choisis un profil ou coche au moins une ligne."); return; }

        var aLire = reglages.Where(r => r.Risque != "Faible")
            .Select(r => $"• {r.Nom} : {r.CeQueCaChange}").ToList();
        var perso = applis.Where(a => !a.Preinstallee).Select(a => a.Nom).ToList();
        var texte = $"{reglages.Count} réglage(s) et {applis.Count} appli(s) à retirer." +
                    (aLire.Count > 0 ? "\n\nÀ lire avant de valider :\n" + string.Join("\n", aLire) : "") +
                    (perso.Count > 0 ? "\n\nInstallées par toi, réinstallables seulement depuis le Microsoft Store (leurs données locales seront perdues) : " + string.Join(", ", perso) : "") +
                    "\n\nUn point de restauration sera créé d'abord. Les réglages restent annulables depuis l'Historique ; les applis livrées avec Windows s'y réinstallent aussi.";
        if (MessageBox.Show(texte, "Confirmer", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        IsEnabled = false;
        try
        {
            var lance = await Operations.EssayerAsync(async () =>
            {
                Statut.Text = "Création du point de restauration...";
                Historique.VerifierDisponible();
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
            });
            if (!lance) MessageBox.Show(Operations.MessageOccupe);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Optimisation impossible", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { IsEnabled = true; }
    }
}
