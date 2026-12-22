using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public sealed class LigneCapteur : INotifyPropertyChanged
{
    public required string Id { get; init; }
    public required string Composant { get; init; }
    public required string Nom { get; init; }
    public required string Type { get; init; }
    private string _valeur = "", _min = "", _max = "";
    public string Valeur { get => _valeur; set => Changer(ref _valeur, value, nameof(Valeur)); }
    public string Min { get => _min; set => Changer(ref _min, value, nameof(Min)); }
    public string Max { get => _max; set => Changer(ref _max, value, nameof(Max)); }
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Ne redessine la case que si le texte a vraiment changé.</summary>
    private void Changer(ref string champ, string valeur, string nom)
    {
        if (champ == valeur) return;
        champ = valeur;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nom));
    }
}

public partial class DashboardPage : UserControl, IDisposable
{
    private readonly Capteurs _capteurs = Capteurs.Partage;
    private readonly ObservableCollection<LigneCapteur> _lignes = new();
    private readonly Dictionary<string, LigneCapteur> _parId = new();
    private readonly DispatcherTimer _minuterie = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _lectureEnCours;

    public DashboardPage()
    {
        InitializeComponent();
        Grille.ItemsSource = _lignes;
        _minuterie.Tick += async (_, _) =>
        {
            // Fenêtre réduite : personne ne regarde, on laisse le processeur tranquille.
            if (System.Windows.Window.GetWindow(this)?.WindowState == System.Windows.WindowState.Minimized) return;
            try { await RafraichirAsync(); }
            catch (Exception ex)
            {
                _minuterie.Stop();   // sinon la même erreur reviendrait toutes les 2 secondes
                Statut.Text = "Lecture des capteurs interrompue : " + ex.Message + " Changez d'écran puis revenez pour réessayer.";
                Journal.Ecrire("Erreur capteurs : " + ex);
            }
        };
        Loaded += async (_, _) =>
        {
            try
            {
                await Task.Run(_capteurs.Ouvrir);
                await RafraichirAsync();
                DemarrerMinuterie();
            }
            catch (Exception ex)
            {
                Statut.Text = "Impossible de lire les capteurs : " + ex.Message;
                Journal.Ecrire("Erreur capteurs : " + ex);
            }
        };
        Unloaded += (_, _) => _minuterie.Stop();
    }

    /// <summary>L'ouverture des capteurs prend du temps : l'écran a pu être quitté entre-temps.</summary>
    private void DemarrerMinuterie()
    {
        if (IsLoaded) _minuterie.Start();
    }

    private async Task RafraichirAsync()
    {
        if (_lectureEnCours) return;
        _lectureEnCours = true;
        try
        {
            var (mesures, pilote) = await Task.Run(() => (_capteurs.Lire(), PiloteCapteurs.EstInstalle));
            foreach (var m in mesures)
            {
                if (!_parId.TryGetValue(m.Id, out var ligne))
                {
                    ligne = new LigneCapteur { Id = m.Id, Composant = m.Composant, Nom = m.Nom, Type = Traduire(m.Type) };
                    _parId[m.Id] = ligne;
                    _lignes.Add(ligne);
                }
                ligne.Valeur = Formater(m.Valeur, m.Type);
                ligne.Min = Formater(m.Min, m.Type);
                ligne.Max = Formater(m.Max, m.Type);
            }
            var ventilos = mesures.Count(m => m.Type == SensorType.Fan);
            Statut.Text = $"{mesures.Count} capteurs, dont {ventilos} ventilateur(s). Mise à jour toutes les 2 secondes." +
                          (ventilos == 0 ? " Aucun ventilateur détecté : situation fréquente sur les ordinateurs portables, dont le constructeur verrouille l'accès." : "");
            PanneauPilote.Visibility = pilote ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        }
        finally { _lectureEnCours = false; }
    }

    private async void InstallerPilote_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        BoutonPilote.IsEnabled = false;
        _minuterie.Stop();
        try
        {
            var r = await PiloteCapteurs.InstallerAsync(t => Dispatcher.BeginInvoke(() => TextePilote.Text = t));
            TextePilote.Text = r.Message;
            if (r.Ok)
            {
                _lignes.Clear();
                _parId.Clear();
                await RafraichirAsync();
            }
            System.Windows.MessageBox.Show(r.Message, "Pilote des capteurs");
        }
        finally
        {
            BoutonPilote.IsEnabled = true;
            DemarrerMinuterie();
        }
    }

    private static string Traduire(SensorType t) => t switch
    {
        SensorType.Temperature => "Température",
        SensorType.Fan => "Ventilateur",
        SensorType.Control => "Commande ventilateur",
        SensorType.Load => "Charge",
        SensorType.Power => "Puissance",
        _ => t.ToString()
    };

    private static string Formater(float? v, SensorType t) => v is null ? "-" : t switch
    {
        SensorType.Temperature => $"{v:0.0} °C",
        SensorType.Fan => $"{v:0} tr/min",
        SensorType.Control or SensorType.Load => $"{v:0.0} %",
        SensorType.Power => $"{v:0.0} W",
        _ => $"{v:0.##}"
    };

    public void Dispose()
    {
        _minuterie.Stop();
    }
}
