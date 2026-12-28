using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.ServiceProcess;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Un palier de la courbe personnalisée. Déplacer un curseur entraîne ses voisins : la vitesse ne baisse jamais quand la température monte.</summary>
public sealed class PointCourbe(int temperature, int puissance, Action<PointCourbe> change) : INotifyPropertyChanged
{
    private int _puissance = puissance;
    public string Temperature => $"{temperature} °C";
    public string Libelle => $"Vitesse à {temperature} °C, en %";
    public int Minimum => ReglageVentilateur.Minimum;
    public int Puissance
    {
        get => _puissance;
        set
        {
            if (_puissance == value) return;
            _puissance = value;
            PropertyChanged?.Invoke(this, new(nameof(Puissance)));
            change(this);
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Un ventilateur et le réglage choisi à l'écran, pas encore appliqué.</summary>
public sealed class LigneVentilateur : INotifyPropertyChanged
{
    private ProfilVentilateur _profil;
    private string _mesure = "";

    public LigneVentilateur(string id, string prise, ReglageVentilateur? reglage)
    {
        (Id, Prise, Nom, _profil) = (id, prise, EtatVentilateur.Traduire(prise), reglage?.Profil ?? ProfilVentilateur.Bios);
        var puissances = ReglageVentilateur.Normaliser(reglage?.Puissances);
        Points = ReglageVentilateur.Paliers.Select((t, i) => new PointCourbe(t, puissances[i], Entrainer)).ToList();
    }

    public string Id { get; }
    public string Prise { get; }
    public string Nom { get; }
    public IReadOnlyList<PointCourbe> Points { get; }

    /// <summary>Vitesse mesurée, mise à jour toutes les deux secondes.</summary>
    public string Mesure { get => _mesure; set { if (_mesure == value) return; _mesure = value; Signaler(); } }

    public bool Bios { get => Est(ProfilVentilateur.Bios); set => Choisir(value, ProfilVentilateur.Bios); }
    public bool Silencieux { get => Est(ProfilVentilateur.Silencieux); set => Choisir(value, ProfilVentilateur.Silencieux); }
    public bool Equilibre { get => Est(ProfilVentilateur.Equilibre); set => Choisir(value, ProfilVentilateur.Equilibre); }
    public bool Performance { get => Est(ProfilVentilateur.Performance); set => Choisir(value, ProfilVentilateur.Performance); }
    public bool Personnalise { get => Est(ProfilVentilateur.Personnalise); set => Choisir(value, ProfilVentilateur.Personnalise); }

    private bool Est(ProfilVentilateur p) => _profil == p;

    private void Choisir(bool coche, ProfilVentilateur profil)
    {
        if (!coche || _profil == profil) return;
        _profil = profil;
        // « Personnalisé » part du dernier profil choisi.
        if (profil is not (ProfilVentilateur.Bios or ProfilVentilateur.Personnalise))
            foreach (var (point, p) in Points.Zip(ReglageVentilateur.Courbe(profil))) point.Puissance = p;
        PropertyChanged?.Invoke(this, new(null));   // tous les boutons de la ligne
    }

    private void Entrainer(PointCourbe deplace)
    {
        var i = Points.ToList().IndexOf(deplace);
        if (i > 0 && Points[i - 1].Puissance > deplace.Puissance) Points[i - 1].Puissance = deplace.Puissance;
        if (i < Points.Count - 1 && Points[i + 1].Puissance < deplace.Puissance) Points[i + 1].Puissance = deplace.Puissance;
    }

    public ReglageVentilateur Reglage() => new() { Id = Id, Nom = Nom, Profil = _profil, Puissances = Points.Select(p => p.Puissance).ToArray() };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Signaler([CallerMemberName] string? nom = null) => PropertyChanged?.Invoke(this, new(nom));
}

public partial class VentilateursPage : UserControl, IDisposable
{
    private readonly ObservableCollection<LigneVentilateur> _lignes = new();
    private readonly DispatcherTimer _minuterie = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _lecture;

    /// <summary>Tout ce que l'écran affiche, lu hors du fil d'affichage.</summary>
    internal sealed record Situation(LectureVentilateurs Lecture, IReadOnlyList<ReglageVentilateur> Reglages,
        ServiceControllerStatus? Service, string? AlerteService, bool PiloteInstalle, bool Portable = false);

    public VentilateursPage()
    {
        InitializeComponent();
        Liste.ItemsSource = _lignes;
        _minuterie.Tick += async (_, _) =>
        {
            if (Window.GetWindow(this)?.WindowState != WindowState.Minimized) await ActualiserAsync();
        };
        Loaded += async (_, _) => { await ActualiserAsync(); if (IsLoaded) _minuterie.Start(); };
        Unloaded += (_, _) => _minuterie.Stop();
    }

    // ---------- Affichage ----------

    private async Task ActualiserAsync()
    {
        if (_lecture) return;
        _lecture = true;
        try
        {
            Afficher(await Task.Run(() => new Situation(Capteurs.Partage.LireVentilateurs(), ReglagesVentilateurs.Lire(),
                InstallationVentilateurs.Etat, ReglagesVentilateurs.LireEtat()?.Alerte, PiloteCapteurs.EstInstalle, ConfigurationPc.EstPortable)));
        }
        catch (Exception ex)
        {
            _minuterie.Stop();   // sinon la même erreur reviendrait toutes les deux secondes
            Statut.Text = "Lecture impossible : " + ex.Message + " Changez d'écran puis revenez pour réessayer.";
            Journal.Ecrire("Ventilateurs, lecture : " + ex);
        }
        finally { _lecture = false; }
    }

    internal void Afficher(Situation s)
    {
        foreach (var v in s.Lecture.Ventilateurs)
        {
            var ligne = _lignes.FirstOrDefault(l => l.Id == v.Id);
            var reglage = s.Reglages.FirstOrDefault(r => r.Id == v.Id);
            if (ligne is null)
            {
                // Une prise vide annonce 0 tr/min : l'afficher ferait croire à une panne.
                if (v.Tours is not > 0 && reglage is null or { Profil: ProfilVentilateur.Bios }) continue;
                _lignes.Add(ligne = new LigneVentilateur(v.Id, v.Prise, reglage));
            }
            ligne.Mesure = (v.Tours is { } t ? $"{t:0} tr/min" : "Vitesse inconnue") + (v.Puissance is { } p ? $"  ·  {p:0} %" : "");
        }
        Boutons.IsEnabled = !Operations.EnCours;
        BoutonAppliquer.IsEnabled = _lignes.Count > 0;
        BoutonOrigine.Visibility = s.Service is null ? Visibility.Collapsed : Visibility.Visible;
        Statut.Text = Resumer(s, _lignes.Count);

        // Sur un portable, prévenir avant d'installer un pilote qui ne servira probablement à rien ici.
        var alerte = !s.PiloteInstalle && s.Portable
            ? "Probablement non disponible sur ce PC : sur la plupart des ordinateurs portables, le constructeur bloque le réglage des ventilateurs. " +
              "Pour le vérifier, il faut installer un pilote gratuit et signé, PawnIO, qui peut être désinstallé depuis l'Historique."
            : !s.PiloteInstalle ? "Un pilote gratuit et signé, PawnIO, est nécessaire pour accéder aux ventilateurs. Il peut être désinstallé à tout moment depuis l'Historique."
            : s.Service is null ? null
            : InstallationVentilateurs.Evaluer(s.Service == ServiceControllerStatus.Running, s.AlerteService)?.Detail;
        Alerte.Text = alerte ?? "";
        PanneauAlerte.Visibility = alerte is null ? Visibility.Collapsed : Visibility.Visible;
        BoutonPilote.Content = s.Portable ? "Vérifier quand même" : "Installer le pilote";
        BoutonPilote.Visibility = s.PiloteInstalle ? Visibility.Collapsed : Visibility.Visible;
    }

    internal static string Resumer(Situation s, int nombre)
    {
        if (nombre == 0)
            return s.PiloteInstalle ? "Non disponible sur ce PC : aucun ventilateur réglable n'a été trouvé. " + (s.Portable
                ? "Sur la plupart des ordinateurs portables, le constructeur bloque ce réglage."
                : "La carte mère n'est pas reconnue, ou ses ventilateurs ne se règlent que dans le BIOS.") : "";
        var temperatures = (s.Lecture.Processeur is { } c ? $"Processeur : {c:0} °C. " : "") + (s.Lecture.CarteGraphique is { } g ? $"Carte graphique : {g:0} °C. " : "");
        return temperatures + (s.Service switch
        {
            null => "Les ventilateurs sont gérés par la carte mère.",
            ServiceControllerStatus.Running => "Les réglages sont appliqués en arrière-plan.",
            _ => "Les réglages ne sont pas appliqués.",
        });
    }

    // ---------- Actions ----------

    private async Task AgirAsync(string enCours, Func<Task<string?>> action)
    {
        _minuterie.Stop();
        Boutons.IsEnabled = Liste.IsEnabled = BoutonPilote.IsEnabled = false;
        Statut.Text = enCours;
        string? message = null;
        try
        {
            if (!await Operations.EssayerAsync(async () => message = await action())) message = Operations.MessageOccupe;
        }
        catch (Exception ex)
        {
            message = "L'opération n'a pas abouti. " + ex.Message;
            Journal.Ecrire("Ventilateurs : " + ex);
        }
        Liste.IsEnabled = BoutonPilote.IsEnabled = true;
        await ActualiserAsync();
        if (IsLoaded) _minuterie.Start();
        if (message is not null) MessageBox.Show(message, "Ventilateurs");
    }

    private async void Appliquer_Click(object s, RoutedEventArgs e)
    {
        var reglages = _lignes.Select(l => l.Reglage()).ToList();
        if (BoutonOrigine.Visibility != Visibility.Visible)
        {
            if (reglages.All(r => r.Profil == ProfilVentilateur.Bios)) { MessageBox.Show("Choisissez d'abord un réglage pour au moins un ventilateur.", "Ventilateurs"); return; }
            var autre = await Task.Run(InstallationVentilateurs.AutreLogiciel);
            if (MessageBox.Show("Un service Windows va être installé pour appliquer ces réglages en permanence, même lorsque DépannagePC est fermé. Vous pourrez le retirer depuis cet écran ou depuis l'Historique.\n\n" +
                    "Si une pompe de refroidissement liquide est branchée sur une prise de ventilateur, laissez cette prise sur « Automatique (BIOS) ».\n\n" +
                    (autre is null ? "N'utilisez pas un autre logiciel de réglage des ventilateurs en même temps."
                        : $"Attention : {autre} est ouvert et règle déjà les ventilateurs. Fermez-le et désactivez son lancement automatique avant de continuer."),
                    "Appliquer les réglages", MessageBoxButton.OKCancel, autre is null ? MessageBoxImage.Information : MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        }
        await AgirAsync("Application des réglages...", async () =>
        {
            await Task.Run(() => InstallationVentilateurs.AppliquerAsync(reglages));
            Parcours.Noter("Vitesse des ventilateurs réglée selon la température");
            return null;   // le résultat est visible à l'écran : inutile d'ajouter une fenêtre
        });
    }

    private async void Origine_Click(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show("La carte mère reprend la gestion de tous les ventilateurs et le service est retiré. Les courbes enregistrées sont effacées.",
                "Rétablir la gestion d'origine", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await AgirAsync("Retour à la gestion d'origine...", async () =>
        {
            await Task.Run(InstallationVentilateurs.DesactiverAsync);
            _lignes.Clear();
            return InstallationVentilateurs.RedemarrageNecessaire
                ? "Le service est retiré. Redémarrez le PC pour que la carte mère reprenne la gestion des ventilateurs : ils restent à pleine vitesse d'ici là."
                : null;
        });
    }

    private async void Pilote_Click(object s, RoutedEventArgs e) => await AgirAsync("Installation du pilote...", async () =>
        (await PiloteCapteurs.InstallerAsync(t => Dispatcher.BeginInvoke(() => Statut.Text = t))).Message);

    public void Dispose() => _minuterie.Stop();
}
