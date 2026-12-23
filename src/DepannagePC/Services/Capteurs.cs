using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace DepannagePC.Services;

public sealed record MesureCapteur(string Id, string Composant, string Nom, SensorType Type,
    float? Valeur, float? Min, float? Max);

/// <summary>
/// Lecture des capteurs (températures, ventilateurs, charges) via LibreHardwareMonitor, et commande des
/// ventilateurs de la carte mère pour le service.
/// </summary>
public sealed class Capteurs : IDisposable, IMaterielVentilateurs
{
    private static readonly SensorType[] TypesAffiches =
    {
        SensorType.Temperature, SensorType.Fan, SensorType.Control, SensorType.Load, SensorType.Power
    };

    private readonly Computer _ordinateur;
    private bool _ouvert;
    private readonly object _verrou = new();

    /// <summary>Instance unique partagée par les écrans (le pilote ne doit être ouvert qu'une fois).</summary>
    public static Capteurs Partage { get; } = new();

    /// <param name="pourVentilateurs">Seulement ce que le service utilise : interroger les disques les empêcherait de se mettre en veille.</param>
    public Capteurs(bool pourVentilateurs = false) => _ordinateur = new Computer
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMotherboardEnabled = true,
        IsControllerEnabled = !pourVentilateurs,
        IsStorageEnabled = !pourVentilateurs,
        IsMemoryEnabled = !pourVentilateurs,
    };

    /// <summary>
    /// LibreHardwareMonitor passe par le pilote PawnIO (signé) pour lire CPU et carte mère.
    /// Sans lui, seuls GPU, disques et quelques capteurs restent visibles.
    /// </summary>
    public static bool PawnIoInstalle
    {
        get
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var cle = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            return cle is not null;
        }
    }

    public void Ouvrir()
    {
        lock (_verrou)
        {
            if (_ouvert) return;
            _ordinateur.Open();
            _ouvert = true;
        }
        Journal.Ecrire("Capteurs initialisés : " + string.Join(", ", _ordinateur.Hardware.Select(h => h.Name)));
    }

    public List<MesureCapteur> Lire()
    {
        Ouvrir();
        var mesures = new List<MesureCapteur>();
        lock (_verrou)
        {
            foreach (var materiel in _ordinateur.Hardware)
                Parcourir(materiel, mesures);
        }
        return mesures;
    }

    private static void Parcourir(IHardware materiel, List<MesureCapteur> mesures)
    {
        materiel.Update();
        foreach (var sous in materiel.SubHardware)
            Parcourir(sous, mesures);
        foreach (var capteur in materiel.Sensors)
        {
            if (!TypesAffiches.Contains(capteur.SensorType)) continue;
            mesures.Add(new MesureCapteur(capteur.Identifier.ToString(), materiel.Name, capteur.Name,
                capteur.SensorType, capteur.Value, capteur.Min, capteur.Max));
        }
    }

    // ---------- Ventilateurs ----------

    /// <summary>
    /// Températures et ventilateurs réglables de la carte mère. Celui de la carte graphique reste géré par son
    /// pilote, et une pompe de refroidissement liquide par le BIOS : la ralentir ferait chauffer le processeur.
    /// </summary>
    public LectureVentilateurs LireVentilateurs()
    {
        Ouvrir();
        lock (_verrou)
        {
            return ExclusivitePuce(() =>
            {
                float? processeur = null, graphique = null;
                foreach (var materiel in _ordinateur.Hardware)
                {
                    if (materiel.HardwareType is HardwareType.Storage or HardwareType.Memory) continue;
                    Actualiser(materiel);
                    // « Distance to TjMax » est une marge restante, pas une température.
                    if (materiel.HardwareType == HardwareType.Cpu)
                        processeur = PlusChaud(processeur, materiel, n => !n.Contains("Distance"));
                    else if (materiel.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel)
                        graphique = PlusChaud(graphique, materiel, n => n == "GPU Core");
                }
                return new LectureVentilateurs(processeur, graphique, Commandes().Select(c => new EtatVentilateur(
                    c.Identifier.ToString(), c.Name, Tours(c), c.Value)).ToList());
            });
        }
    }

    private static void Actualiser(IHardware materiel)
    {
        materiel.Update();
        foreach (var sous in materiel.SubHardware) Actualiser(sous);
    }

    private static float? PlusChaud(float? actuel, IHardware materiel, Func<string, bool> retenir) =>
        materiel.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value is > 0 and < 125 && retenir(s.Name))
            .Select(s => s.Value).Append(actuel).Max();

    private IEnumerable<ISensor> Commandes() => _ordinateur.Hardware.Where(h => h.HardwareType == HardwareType.Motherboard)
        .SelectMany(h => h.SubHardware).SelectMany(s => s.Sensors)
        .Where(c => c is { SensorType: SensorType.Control, Control: not null } && !EstPompe(c.Name));

    internal static bool EstPompe(string nom) => nom.Contains("Pump", StringComparison.OrdinalIgnoreCase);

    /// <summary>Vitesse du ventilateur commandé : même nom, sinon même numéro de prise.</summary>
    private static float? Tours(ISensor commande)
    {
        var ventilateurs = commande.Hardware.Sensors.Where(s => s.SensorType == SensorType.Fan).ToList();
        return (ventilateurs.FirstOrDefault(v => v.Name == commande.Name) ?? ventilateurs.FirstOrDefault(v => v.Index == commande.Index))?.Value;
    }

    public void Regler(string id, float puissance) => Commander(id, c => c.SetSoftware(puissance));
    public void Rendre(string id) => Commander(id, c => c.SetDefault());

    private void Commander(string id, Action<IControl> action)
    {
        lock (_verrou)
        {
            var commande = Commandes().FirstOrDefault(c => c.Identifier.ToString() == id)
                           ?? throw new InvalidOperationException($"Ventilateur introuvable : {id}.");
            ExclusivitePuce(() => { action(commande.Control); return true; });
        }
    }

    /// <summary>
    /// Réserve la puce de la carte mère. LibreHardwareMonitor abandonne une commande, sans le dire, si un autre
    /// logiciel de surveillance occupe la puce plus de 10 ms : un ventilateur pourrait rester lent, ou ne pas
    /// être rendu au BIOS. Le verrou, commun à ces logiciels, est donc pris avant l'appel, sur le même fil.
    /// </summary>
    private static T ExclusivitePuce<T>(Func<T> action)
    {
        using var puce = Mutex.OpenExisting(@"Global\Access_ISABUS.HTP.Method");
        try
        {
            if (!puce.WaitOne(TimeSpan.FromSeconds(5))) throw new InvalidOperationException("La carte mère est occupée par un autre logiciel de surveillance.");
        }
        catch (AbandonedMutexException) { /* l'autre logiciel s'est fermé brutalement : le verrou est acquis */ }
        try { return action(); }
        finally { puce.ReleaseMutex(); }
    }

    /// <summary>Ferme le pilote pour qu'il soit rouvert à la prochaine lecture (après installation de PawnIO).</summary>
    public void Reinitialiser() => Dispose();

    public void Dispose()
    {
        lock (_verrou)
        {
            if (_ouvert) _ordinateur.Close();
            _ouvert = false;
        }
    }
}
