using System.Management;
using System.Runtime.InteropServices;

namespace DepannagePC.Services;

/// <summary>Ce que le type de PC permet ou non, pour l'expliquer avant un essai inutile. Lecture seule.</summary>
public static class ConfigurationPc
{
    private static readonly Lazy<bool> Portable = new(LirePortable);

    /// <summary>Vrai pour un ordinateur portable ou une tablette. En cas de doute, faux : aucune fonction n'est déconseillée à tort.</summary>
    public static bool EstPortable => Portable.Value;

    private static bool LirePortable()
    {
        try
        {
            using var recherche = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure");
            using var trouves = recherche.Get();
            foreach (var b in trouves.Cast<ManagementObject>())
                using (b)
                    if (b["ChassisTypes"] is ushort[] types && types.Any(EstBoitierPortable)) return true;
        }
        catch (Exception ex) { Journal.Ecrire("Type de PC : " + ex.Message); }
        return false;
    }

    /// <summary>Types de la norme SMBIOS : portables (8 à 11, 14), tablette (30), convertible (31), détachable (32).</summary>
    internal static bool EstBoitierPortable(ushort type) => type is >= 8 and <= 11 or 14 or >= 30 and <= 32;

    // ---------- Diagnostic ----------

    internal static ResultatDiagnostic? Diagnostiquer() => Expliquer(SanteMateriel.BatteriePresente(), GetSystemMetrics(SessionDistante) != 0);

    /// <summary>
    /// Vérifications que le diagnostic saute volontairement. Les conditions sont les mêmes que dans
    /// <see cref="SanteMateriel"/>, <see cref="ConseilsMateriel"/> et <see cref="ReglagesSuspects"/>.
    /// </summary>
    internal static ResultatDiagnostic Expliquer(bool batterie, bool sessionDistante)
    {
        var raisons = new List<string>();
        if (batterie)
        {
            raisons.Add("vitesse de la mémoire (rarement réglable sur un ordinateur portable)");
            raisons.Add("mode d'alimentation (l'économie d'énergie peut être voulue sur batterie)");
        }
        else raisons.Add("batterie (ce PC n'en a pas)");
        if (sessionDistante) raisons.Add("fluidité de l'écran (session à distance)");
        return new(Niveau.Info, "Vérifications non prévues pour ce PC", $"Selon sa configuration, ces points n'ont pas été vérifiés : {string.Join(", ", raisons)}. Ce n'est pas un problème.");
    }

    private const int SessionDistante = 0x1000;
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int numero);
}
