using System.Management;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>PC géré par une entreprise ou une école : ses règles sont voulues, l'application n'y touche pas.</summary>
public static class Organisation
{
    public const string Refus = "Ce PC est géré par une organisation : ses règles ne sont pas modifiées. Contactez son service informatique.";

    public static bool GereCePc()
    {
        using (var recherche = new ManagementObjectSearcher("SELECT PartOfDomain FROM Win32_ComputerSystem"))
        using (var trouves = recherche.Get())
            foreach (var pc in trouves.Cast<ManagementObject>())
                using (pc)
                    if (pc["PartOfDomain"] is true) return true;
        // PC joint à Microsoft Entra (ex-Azure AD). Un simple compte professionnel ajouté dans Windows n'apparaît pas ici.
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var jointure = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo");
        return jointure is { SubKeyCount: > 0 };
    }
}
