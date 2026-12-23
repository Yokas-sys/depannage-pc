using System.IO;
using System.Management;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>État de Defender tel que Windows le rapporte.</summary>
public sealed record EtatDefender(bool Actif, bool TempsReel, DateTime? Definitions);

/// <summary>
/// Réactive et remet à jour l'antivirus de Windows, avec son propre outil (MpCmdRun). L'opération ne
/// s'annule pas : revenir en arrière désactiverait la protection du PC.
/// </summary>
public static class ReparationDefender
{
    private const string EspaceWmi = @"root\Microsoft\Windows\Defender";
    private const string CleStrategies = @"SOFTWARE\Policies\Microsoft\Windows Defender";

    private static readonly (string Cle, string Nom)[] Strategies =
    {
        (CleStrategies, "DisableAntiSpyware"),
        (CleStrategies, "DisableAntiVirus"),
        (CleStrategies + @"\Real-Time Protection", "DisableRealtimeMonitoring"),
        (CleStrategies + @"\Real-Time Protection", "DisableBehaviorMonitoring"),
        (CleStrategies + @"\Real-Time Protection", "DisableOnAccessProtection"),
        (CleStrategies + @"\Real-Time Protection", "DisableScanOnRealtimeEnable"),
        (CleStrategies + @"\Real-Time Protection", "DisableIOAVProtection"),
    };

    public static async Task<string> ReparerAsync(Action<string> dire)
    {
        var autre = await Task.Run(() => LireAntivirus().FirstOrDefault(a => a is { Actif: true, EstDefender: false }));
        if (autre is not null)
            throw new InvalidOperationException($"{autre.Nom} protège ce PC : Defender est en veille, c'est normal. Pour utiliser Defender, retirez d'abord cet antivirus.");
        var outil = TrouverOutil() ?? throw new InvalidOperationException("Defender est absent de ce Windows. Lancez « Tout réparer », puis redémarrez le PC.");

        await LeverBlocagesAsync(dire);

        dire("Réactivation de Defender...");
        await LancerAsync(outil, "-WdEnable", dire);
        await Task.Run(ActiverTempsReel);

        dire("Remplacement des définitions de virus...");
        await LancerAsync(outil, "-RemoveDefinitions -DynamicSignatures", dire);
        if (await LancerAsync(outil, "-SignatureUpdate", dire) != 0)
        {
            dire("Nouvel essai directement auprès de Microsoft...");
            await LancerAsync(outil, "-SignatureUpdate -MMPC", dire);
        }
        return Conclure(await Task.Run(LireEtat), DateTime.Now);
    }

    private static List<ProduitAntivirus> LireAntivirus()
    {
        try { return Antivirus.Lire(); }
        catch (ManagementException) { return new(); }   // pas de Centre de sécurité sur Windows Server
    }

    private static async Task LeverBlocagesAsync(Action<string> dire)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        var actives = Strategies.Where(s =>
        {
            using var k = hklm.OpenSubKey(s.Cle);
            return k?.GetValue(s.Nom) is int and not 0;
        }).ToList();
        if (actives.Count == 0) return;
        if (await Task.Run(Organisation.GereCePc)) throw new InvalidOperationException(Organisation.Refus);
        foreach (var (cle, nom) in actives)
        {
            using var k = hklm.OpenSubKey(cle, writable: true);
            k?.DeleteValue(nom, throwOnMissingValue: false);
            dire("Blocage de Defender retiré : " + nom);
            Journal.Ecrire($"Blocage de Defender retiré (non annulable) : {cle}\\{nom}");
        }
    }

    /// <summary>MpCmdRun.exe de la version la plus récente : Defender se met à jour dans son propre dossier.</summary>
    private static string? TrouverOutil()
    {
        var versions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender\Platform");
        var dossiers = Directory.Exists(versions) ? Directory.GetDirectories(versions) : Array.Empty<string>();
        return dossiers.OrderByDescending(d => NumeroVersion(Path.GetFileName(d)))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender"))
            .Select(d => Path.Combine(d, "MpCmdRun.exe")).FirstOrDefault(File.Exists);
    }

    /// <summary>« 4.18.25110.5-0 » : comparé en nombres, car 4.18.9 précède 4.18.10.</summary>
    internal static Version NumeroVersion(string dossier) => Version.TryParse(dossier.Split('-')[0], out var v) ? v : new Version();

    private static Task<int> LancerAsync(string outil, string arguments, Action<string> dire) =>
        ExecuteurCommande.ExecuterAsync(outil, arguments, ExecuteurCommande.EncodageOem, dire, CancellationToken.None);

    /// <summary>Protection en temps réel coupée dans les réglages de Defender, et non par une stratégie.</summary>
    private static void ActiverTempsReel()
    {
        try
        {
            using var preferences = new ManagementClass(EspaceWmi, "MSFT_MpPreference", null);
            using var parametres = preferences.GetMethodParameters("Set");
            parametres["DisableRealtimeMonitoring"] = false;
            preferences.InvokeMethod("Set", parametres, null)?.Dispose();
        }
        catch (ManagementException ex) { Journal.Ecrire("Protection en temps réel : " + ex.Message); }   // l'état est relu ensuite
    }

    public static EtatDefender? LireEtat()
    {
        try
        {
            using var recherche = new ManagementObjectSearcher(EspaceWmi, "SELECT AntivirusEnabled, RealTimeProtectionEnabled, AntivirusSignatureLastUpdated FROM MSFT_MpComputerStatus");
            using var trouves = recherche.Get();
            foreach (var e in trouves.Cast<ManagementObject>())
                using (e)
                    return new(e["AntivirusEnabled"] is true, e["RealTimeProtectionEnabled"] is true,
                        e["AntivirusSignatureLastUpdated"] is string date ? ManagementDateTimeConverter.ToDateTime(date) : null);
        }
        catch (ManagementException ex) { Journal.Ecrire("État de Defender : " + ex.Message); }
        return null;
    }

    /// <summary>Le bilan décrit l'état relu, jamais ce que la réparation espérait obtenir.</summary>
    internal static string Conclure(EtatDefender? etat, DateTime maintenant)
    {
        if (etat is not { Actif: true })
            throw new InvalidOperationException("Defender reste inactif. Redémarrez le PC, puis relancez la réparation. Si le problème persiste, lancez « Tout réparer ».");
        if (!etat.TempsReel)
            throw new InvalidOperationException("Defender est actif, mais pas sa protection en temps réel. Activez-la dans Sécurité Windows, « Protection contre les virus et menaces ».");
        return etat.Definitions is { } d && (maintenant - d).TotalDays <= 3
            ? $"Defender est actif et à jour (définitions du {d:dd/MM/yyyy})."
            : "Defender est actif, mais ses définitions de virus sont anciennes. Vérifiez la connexion Internet, puis relancez la réparation.";
    }
}
