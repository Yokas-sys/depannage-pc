using System.Management;
using System.Reflection;

namespace DepannagePC.Services;

/// <summary>État réel du pare-feu, stratégies d'entreprise comprises, en lecture seule.</summary>
public static class PareFeu
{
    private const int Public = 4;

    public static ResultatDiagnostic Diagnostiquer()
    {
        var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2") ?? throw new InvalidOperationException("pare-feu Windows introuvable.");
        var pareFeu = Activator.CreateInstance(type)!;
        object? Lire(string nom, params object[] arguments) =>
            type.InvokeMember(nom, BindingFlags.GetProperty, null, pareFeu, arguments);

        // Profils de réseau : 1 domaine, 2 privé, 4 public. Plusieurs peuvent être utilisés à la fois.
        var utilises = Convert.ToInt32(Lire("CurrentProfileTypes"));
        var coupes = new[] { 1, 2, Public }.Where(p => !Convert.ToBoolean(Lire("FirewallEnabled", p))).Sum();
        return Evaluer(utilises, coupes, coupes == 0 ? Array.Empty<string>() : AutresPareFeu());
    }

    /// <summary>Pare-feu d'une suite de sécurité, qui remplace celui de Windows.</summary>
    private static string[] AutresPareFeu()
    {
        try
        {
            using var recherche = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM FirewallProduct");
            using var trouves = recherche.Get();
            return trouves.Cast<ManagementObject>().Where(p => (Convert.ToInt32(p["productState"] ?? 0) & 0xF000) == 0x1000)
                .Select(p => p["displayName"]?.ToString() ?? "?").ToArray();
        }
        catch (ManagementException) { return Array.Empty<string>(); }   // centre de sécurité absent (Windows Server)
    }

    internal static ResultatDiagnostic Evaluer(int utilises, int coupes, IReadOnlyCollection<string> autres)
    {
        if (autres.Count > 0) return new(Niveau.Ok, "Pare-feu actif", string.Join(", ", autres) + ".");
        if ((utilises & coupes) != 0)
            return new(Niveau.Probleme, "Pare-feu désactivé", "Les connexions entrantes ne sont pas filtrées. Réactivez le pare-feu de Windows, sauf s'il a été désactivé volontairement par un technicien.", "Ouvrir") { Lien = "windowsdefender://network/" };
        if ((coupes & Public) != 0)
            return new(Niveau.Attention, "Pare-feu désactivé sur les réseaux publics", "Il est actif sur le réseau actuel, mais pas sur un Wi-Fi public (gare, hôtel, café).", "Ouvrir") { Lien = "windowsdefender://network/" };
        return new(Niveau.Ok, "Pare-feu actif", "Le pare-feu de Windows filtre les connexions.");
    }
}
