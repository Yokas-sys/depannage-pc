using System.Management;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>
/// Garde-fous : point de restauration système avant toute action risquée.
/// </summary>
public static class Securite
{
    private const string CleFrequence = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
    private const string NomFrequence = "SystemRestorePointCreationFrequency";

    public static Task<(bool ok, string message)> CreerPointRestaurationAsync(string description) =>
        Task.Run(() => CreerPointRestauration(description));

    private static (bool ok, string message) CreerPointRestauration(string description)
    {
        // Windows refuse par défaut plus d'un point de restauration par 24 h.
        // On lève temporairement cette limite, puis on remet la valeur d'origine.
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var cle = hklm.CreateSubKey(CleFrequence, writable: true);
        var ancienneValeur = cle?.GetValue(NomFrequence);
        var ancienType = ancienneValeur is null ? RegistryValueKind.DWord : cle!.GetValueKind(NomFrequence);
        try
        {
            cle?.SetValue(NomFrequence, 0, RegistryValueKind.DWord);

            using var classe = new ManagementClass(new ManagementScope(@"\\.\root\default"),
                new ManagementPath("SystemRestore"), null);
            using var parametres = classe.GetMethodParameters("CreateRestorePoint");
            parametres["Description"] = description;
            parametres["RestorePointType"] = 12;  // MODIFY_SETTINGS
            parametres["EventType"] = 100;        // BEGIN_SYSTEM_CHANGE
            using var resultat = classe.InvokeMethod("CreateRestorePoint", parametres, null);
            var code = Convert.ToUInt32(resultat?["ReturnValue"] ?? 1u);

            if (code == 0)
            {
                Journal.Ecrire($"Point de restauration créé : {description}");
                return (true, "Point de restauration créé.");
            }
            Journal.Ecrire($"Échec du point de restauration (code {code})");
            return (false, $"Windows a refusé de créer le point de restauration (code {code}).\n" +
                           "La protection du système est peut-être désactivée sur C: " +
                           "(Panneau de configuration > Système > Protection du système).");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Échec du point de restauration : " + ex.Message);
            return (false, "Impossible de créer le point de restauration : " + ex.Message);
        }
        finally
        {
            try
            {
                if (ancienneValeur is null) cle?.DeleteValue(NomFrequence, throwOnMissingValue: false);
                else cle?.SetValue(NomFrequence, ancienneValeur, ancienType);
            }
            catch { /* best effort */ }
        }
    }
}
