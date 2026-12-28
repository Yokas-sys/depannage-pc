using System.IO;
using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Une information et sa valeur, telles qu'affichées.</summary>
public sealed record LigneDetail(string Nom, string Valeur);

/// <summary>Un arrêt, prêt à afficher.</summary>
public sealed class LigneArret(Arret arret, bool ouvert)
{
    public bool Ouvert { get; set; } = ouvert;
    public string Quand { get; } = $"{arret.Moment:dd/MM/yyyy à HH:mm}";
    public string Titre { get; } = Arrets.Titre(arret);
    public string Explication { get; } = Arrets.Expliquer(arret);
    public List<LigneDetail> Details { get; } = Arrets.Details(arret).Select(d => new LigneDetail(d.Nom, d.Valeur)).ToList();
    public List<LigneDetail> Evenements { get; } = arret.Evenements.Select(e => new LigneDetail($"{e.Date:HH:mm:ss}", e.Texte)).ToList();
    public string TitreEvenements { get; } = (arret.Cause, arret.Evenements.Count) switch
    {
        (CauseArret.Affichage, _) => "Signalements",
        (_, 0) => "Aucune erreur enregistrée dans les dix minutes précédentes.",
        _ => "Erreurs et avertissements autour de l'arrêt",
    };

    public string EnTexte() => string.Join(Environment.NewLine,
        new[] { $"{Quand} : {Titre}", Explication }.Concat(Details.Select(d => $"{d.Nom} : {d.Valeur}")).Append(TitreEvenements).Concat(Evenements.Select(e => $"{e.Nom}  {e.Valeur}")));
}

public partial class ArretsPage : UserControl
{
    private IReadOnlyCollection<Arret> _arrets = [];
    private IReadOnlyCollection<ResultatDiagnostic> _pistes = [];
    private int _jours;

    public ArretsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LireAsync();
    }

    private async Task LireAsync()
    {
        if (!BoutonActualiser.IsEnabled) return;
        BoutonActualiser.IsEnabled = BoutonRapport.IsEnabled = false;
        Statut.Text = "Lecture des journaux et des fichiers de plantage...";
        try
        {
            var (arrets, jours, reglage) = await Task.Run(() => (LectureArrets.Lire(), Plantages.JoursCouverts("System"), ReglagesSuspects.EnregistrementPlantages()));
            Afficher(arrets, jours, reglage);
            BoutonFichiers.IsEnabled = Directory.Exists(LectureArrets.DossierVidages);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Arrêts et plantages : " + ex);
            Statut.Text = "Lecture impossible : " + ex.Message;
        }
        finally { BoutonActualiser.IsEnabled = true; }
    }

    /// <param name="reglage">Avertissement si Windows n'enregistre pas les plantages, avec sa correction.</param>
    internal void Afficher(IReadOnlyCollection<Arret> arrets, int jours, ResultatDiagnostic? reglage)
    {
        (_arrets, _jours) = (arrets, jours);
        _pistes = Arrets.Pistes(arrets);
        Statut.Text = Arrets.Resumer(arrets, jours);
        Pistes.Resultats = reglage is null ? _pistes : _pistes.Prepend(reglage).ToList();
        PanneauPistes.Visibility = _pistes.Count > 0 || reglage is not null ? Visibility.Visible : Visibility.Collapsed;
        TitreListe.Visibility = arrets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Liste.ItemsSource = arrets.Select((a, i) => new LigneArret(a, ouvert: i == 0)).ToList();
        BoutonRapport.IsEnabled = arrets.Count > 0;
    }

    private async void Actualiser_Click(object s, RoutedEventArgs e) => await LireAsync();

    private async void Pistes_Corrige(object? s, EventArgs e) => await LireAsync();

    private async void Rapport_Click(object s, RoutedEventArgs e)
    {
        BoutonRapport.IsEnabled = false;
        try
        {
            var materiel = await Task.Run(Rapport.LireMateriel);
            Statut.Text = await Dialogues.EnregistrerPageAsync("Enregistrer le rapport", "Arrêts", Arrets.EnHtml(Environment.MachineName, DateTime.Now, materiel, _arrets, _pistes, _jours));
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Rapport des arrêts : " + ex);
            Statut.Text = "Le rapport n'a pas pu être enregistré : " + ex.Message;
        }
        finally { BoutonRapport.IsEnabled = true; }
    }

    private void Fichiers_Click(object s, RoutedEventArgs e) => Ouvrir(LectureArrets.DossierVidages);

    private void Observateur_Click(object s, RoutedEventArgs e) => Ouvrir(Path.Combine(Environment.SystemDirectory, "eventvwr.msc"));

    private void Ouvrir(string chemin)
    {
        try { Liens.Ouvrir(chemin); }
        catch (Exception ex) { Statut.Text = $"Ouverture impossible ({chemin}) : {ex.Message}"; }
    }

    private void Copier_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button { DataContext: LigneArret ligne }) return;
        // Le presse-papiers peut être retenu un instant par un autre programme.
        try
        {
            Clipboard.SetText(ligne.EnTexte());
            Statut.Text = "Informations copiées.";
        }
        catch (System.Runtime.InteropServices.ExternalException ex) { Statut.Text = "Copie impossible, réessayez : " + ex.Message; }
    }
}
