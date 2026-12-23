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
            var (mesures, pilote, temperature) = await Task.Run(() =>
            {
                var installe = PiloteCapteurs.EstInstalle;
                return (_capteurs.Lire(), installe, TemperatureLisible(installe));
            });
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
            AfficherEmpechement(TestCharge.Empechement(pilote, temperature, !SurBatterie));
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

    // ---------- Test de charge ----------

    private CancellationTokenSource? _test;
    private (bool Pilote, bool Lisible)? _temperature;

    private static bool SurBatterie => System.Windows.SystemParameters.PowerLineStatus == System.Windows.PowerLineStatus.Offline;

    /// <summary>Le test a besoin de cette température. Lue avec la même méthode que lui, et une seule fois tant que le pilote ne change pas.</summary>
    private bool TemperatureLisible(bool pilote)
    {
        if (_temperature is { } t && t.Pilote == pilote) return t.Lisible;
        var lisible = false;
        try { lisible = _capteurs.LireVentilateurs().Processeur is not null; }
        catch (Exception ex) { Journal.Ecrire("Température du processeur : " + ex.Message); }
        _temperature = (pilote, lisible);
        return lisible;
    }

    /// <summary>Dit avant le clic pourquoi le test n'est pas possible sur ce PC.</summary>
    internal void AfficherEmpechement(string? raison)
    {
        if (_test is not null) return;   // pendant le test, le bouton sert à l'arrêter
        BoutonTest.IsEnabled = raison is null;
        EmpechementTest.Text = raison ?? "";
        EmpechementTest.Visibility = raison is null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }

    private async void Test_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_test is not null) { _test.Cancel(); return; }
        if (SurBatterie) { AfficherEmpechement(TestCharge.Empechement(true, true, secteur: false)); return; }   // débranché depuis la dernière lecture
        using var arret = _test = new CancellationTokenSource();
        TitreTest.Text = "Test en cours";
        TitreTest.ClearValue(ForegroundProperty);
        BoutonTest.Content = "Arrêter";
        (ProgressionTest.Maximum, ProgressionTest.Value) = (TestCharge.Duree.TotalSeconds, 0);
        ProgressionTest.Visibility = System.Windows.Visibility.Visible;
        try
        {
            if (!await Operations.EssayerAsync(async () => AfficherTest(TestCharge.Evaluer(await TestCharge.LancerAsync(
                    () => _capteurs.LireVentilateurs().Processeur, TestCharge.Duree, TimeSpan.FromSeconds(1), new Progress<AvancementTest>(AfficherAvancement), arret.Token)))))
                (TitreTest.Text, TexteTest.Text) = ("Test non lancé", Operations.MessageOccupe);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Test de charge : " + ex);
            (TitreTest.Text, TexteTest.Text) = ("Test non effectué", ex.Message);
        }
        finally
        {
            _test = null;
            BoutonTest.Content = "Relancer le test";
            ProgressionTest.Visibility = System.Windows.Visibility.Collapsed;
        }
    }

    private void AfficherAvancement(AvancementTest a)
    {
        if (_test is null) return;   // dernier message arrivé après la fin du test
        ProgressionTest.Value = a.Secondes;
        TexteTest.Text = $"Processeur : {a.Temperature:0} °C, maximum {a.Maximum:0} °C. Encore {Math.Max(0, TestCharge.Duree.TotalSeconds - a.Secondes):0} secondes. Le PC peut être plus lent et plus bruyant.";
    }

    internal void AfficherTest(ResultatDiagnostic r)
    {
        (TitreTest.Text, TexteTest.Text) = (r.Titre, r.Technicien is null ? r.Detail : $"{r.Detail}\n{AvisTechnicien.Titre}. {AvisTechnicien.Conseil}");
        TitreTest.Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(r.Niveau is Niveau.Probleme ? "#FCA5A5" : r.Niveau is Niveau.Attention ? "#FBBF24" : "#F3F4F6")!;
        Journal.Ecrire($"Test de charge : {r.Titre}. {r.Detail}");
        Parcours.Noter($"Test de refroidissement : {r.Titre.ToLowerInvariant()}");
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
        _test?.Cancel();
    }
}
