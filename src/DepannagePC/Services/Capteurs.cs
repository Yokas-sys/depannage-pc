using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace DepannagePC.Services;

public sealed record MesureCapteur(string Id, string Composant, string Nom, SensorType Type,
    float? Valeur, float? Min, float? Max);

/// <summary>
/// Lecture des capteurs (températures, ventilateurs, charges) via LibreHardwareMonitor.
/// </summary>
public sealed class Capteurs : IDisposable
{
    private static readonly SensorType[] TypesAffiches =
    {
        SensorType.Temperature, SensorType.Fan, SensorType.Control, SensorType.Load, SensorType.Power
    };

    private readonly Computer _ordinateur = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMotherboardEnabled = true,
        IsControllerEnabled = true,
        IsStorageEnabled = true,
        IsMemoryEnabled = true,
    };
    private bool _ouvert;
    private readonly object _verrou = new();

    /// <summary>Instance unique partagée par les écrans (le pilote ne doit être ouvert qu'une fois).</summary>
    public static Capteurs Partage { get; } = new();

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
