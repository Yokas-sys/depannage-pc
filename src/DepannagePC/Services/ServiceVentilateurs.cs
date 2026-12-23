using System.Diagnostics;
using System.ServiceProcess;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>
/// Service Windows qui applique les courbes en arrière-plan, sans fenêtre et sans session ouverte.
/// Il rend la main au BIOS avant chaque arrêt, extinction ou mise en veille.
/// </summary>
public sealed class ServiceVentilateurs : ServiceBase
{
    public const string Nom = "DepannagePCVentilateurs";
    private static readonly TimeSpan Periode = TimeSpan.FromSeconds(2), PeriodeControle = TimeSpan.FromSeconds(10);
    private const int ErreursTolerees = 5, ControlesAvantBlocage = 6;

    private readonly object _verrou = new();
    private Capteurs? _capteurs;
    private Regulateur? _regulateur;
    private List<ReglageVentilateur> _reglages = new();
    private DateTime _dateReglages;
    private Timer? _minuterie, _surveillance;
    private int _cycles, _cyclesVus, _controlesImmobiles, _erreurs;
    private bool _origineConnue, _enVeille;
    private string? _alerteNotee;

    public ServiceVentilateurs()
    {
        ServiceName = Nom;
        AutoLog = false;   // le journal de l'application suffit
        CanStop = CanShutdown = CanHandlePowerEvent = true;
    }

    // ---------- Vie du service ----------

    protected override void OnStart(string[] args)
    {
        Journal.Ecrire("Service ventilateurs démarré.");
        ReglagesVentilateurs.NoterEtat(null);
        _minuterie = new Timer(_ => Tourner(), null, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        _surveillance = new Timer(_ => Surveiller(), null, PeriodeControle, PeriodeControle);
    }

    protected override void OnStop() => Finir("arrêté");
    protected override void OnShutdown() => Finir("arrêté avec Windows");

    protected override bool OnPowerEvent(PowerBroadcastStatus statut)
    {
        lock (_verrou)
        {
            if (statut == PowerBroadcastStatus.Suspend) { _enVeille = true; Fermer(); }
            // La mise en veille peut réinitialiser la carte mère : tout est rouvert au réveil.
            else if (statut is PowerBroadcastStatus.ResumeAutomatic or PowerBroadcastStatus.ResumeSuspend) _enVeille = false;
        }
        return true;
    }

    private void Finir(string raison)
    {
        lock (_verrou)
        {
            _minuterie?.Dispose();
            _surveillance?.Dispose();
            _enVeille = true;   // un cycle en attente du verrou ne doit rien reprendre
            Fermer();
        }
        Journal.Ecrire("Service ventilateurs " + raison + ".");
    }

    // ---------- Un cycle ----------

    private void Tourner()
    {
        try
        {
            lock (_verrou)
            {
                if (!_enVeille) Reguler();
            }
        }
        finally
        {
            Interlocked.Increment(ref _cycles);
            // Relancée après chaque cycle : deux cycles ne se chevauchent jamais.
            try { _minuterie?.Change(Periode, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
        }
    }

    private void Reguler()
    {
        try
        {
            if (_regulateur is null)
            {
                _capteurs = new Capteurs(pourVentilateurs: true);
                _origineConnue = !Marque.Presente;
                _regulateur = new Regulateur(_capteurs, _origineConnue);
            }
            var date = ReglagesVentilateurs.DateDesReglages;
            if (date != _dateReglages) (_reglages, _dateReglages) = (ReglagesVentilateurs.Lire(), date);

            // Posée avant toute commande : si le service est tué, le suivant sait que l'état du BIOS est perdu.
            if (_reglages.Any(r => r.Profil != ProfilVentilateur.Bios)) Marque.Poser();
            _regulateur.Tourner(_reglages);
            _erreurs = 0;
            Signaler(_regulateur.Alerte);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Service ventilateurs : " + ex);
            Fermer();
            if (++_erreurs < ErreursTolerees) return;
            Signaler("Les capteurs de la carte mère ne répondent plus : les ventilateurs sont gérés par le BIOS.");
            _enVeille = true;   // ne plus insister jusqu'au prochain démarrage
        }
    }

    /// <summary>Le fichier n'est écrit que lorsque la situation change, pas toutes les deux secondes.</summary>
    private void Signaler(string? alerte)
    {
        // Sans le nombre de degrés, qui change à chaque lecture.
        var cle = alerte is null ? null : string.Concat(alerte.Where(c => !char.IsDigit(c)));
        if (cle == _alerteNotee) return;
        _alerteNotee = cle;
        Journal.Ecrire("Ventilateurs : " + (alerte ?? "situation normale."));
        ReglagesVentilateurs.NoterEtat(alerte);
    }

    /// <summary>Rend les ventilateurs au BIOS et ferme le pilote.</summary>
    private void Fermer()
    {
        try
        {
            if (_regulateur?.RendreTout() == true) Marque.Retirer();
            // LibreHardwareMonitor rétablit en se fermant l'état trouvé à l'ouverture. Après un arrêt brutal, ce serait
            // une ancienne vitesse, peut-être trop basse : les ventilateurs restent alors à pleine vitesse.
            if (_origineConnue) _capteurs?.Dispose();
        }
        catch (Exception ex) { Journal.Ecrire("Fermeture des capteurs : " + ex.Message); }
        finally { (_regulateur, _capteurs) = (null, null); }
    }

    /// <summary>
    /// Un pilote bloqué figerait la vitesse des ventilateurs : sans aucun cycle en une minute, le service s'arrête net et
    /// Windows le relance. Compter les cycles, plutôt que les secondes, évite une fausse alerte au réveil du PC.
    /// </summary>
    private void Surveiller()
    {
        var cycles = Volatile.Read(ref _cycles);
        _controlesImmobiles = cycles == _cyclesVus ? _controlesImmobiles + 1 : 0;
        _cyclesVus = cycles;
        if (_controlesImmobiles < ControlesAvantBlocage) return;
        Journal.Ecrire("Service ventilateurs bloqué : relance.");
        using var moi = Process.GetCurrentProcess();
        moi.Kill();
    }

    /// <summary>
    /// Clé de registre « volatile » : Windows l'efface à chaque redémarrage, en même temps que le BIOS
    /// reprend ses propres réglages.
    /// </summary>
    internal static class Marque
    {
        private const string Cle = @"SOFTWARE\DepannagePC.VentilateursActifs";
        private static RegistryKey Racine => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        public static bool Presente
        {
            get { using var r = Racine; using var k = r.OpenSubKey(Cle); return k is not null; }
        }
        public static void Poser() { using var r = Racine; using var k = r.CreateSubKey(Cle, true, RegistryOptions.Volatile); }
        public static void Retirer() { using var r = Racine; r.DeleteSubKey(Cle, throwOnMissingSubKey: false); }
    }
}
