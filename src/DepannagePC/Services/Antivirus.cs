using System.Management;

namespace DepannagePC.Services;

/// <summary>Etat : champ productState de Windows, voir <see cref="Diagnostic.EvaluerAntivirus"/>.</summary>
public sealed record ProduitAntivirus(string Nom, int Etat, bool EstDefender)
{
    public bool Actif => (Etat & 0xF000) == 0x1000;
}

/// <summary>Antivirus déclarés au Centre de sécurité de Windows, en lecture seule.</summary>
public static class Antivirus
{
    /// <summary>Identifiant fixe de l'antivirus de Windows, le même dans toutes les langues.</summary>
    private const string IdDefender = "{D68DDC3A-831F-4fae-9E44-DA132C1ACF46}";

    public static List<ProduitAntivirus> Lire()
    {
        using var recherche = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, instanceGuid, productState FROM AntiVirusProduct");
        using var trouves = recherche.Get();
        var liste = new List<ProduitAntivirus>();
        foreach (var p in trouves.Cast<ManagementObject>())
            using (p)
                liste.Add(new(p["displayName"]?.ToString() ?? "?", Convert.ToInt32(p["productState"] ?? 0),
                    IdDefender.Equals(p["instanceGuid"]?.ToString(), StringComparison.OrdinalIgnoreCase)));
        return liste;
    }

    /// <summary>
    /// Après le retrait d'un antivirus : dit si le PC est protégé. Defender se réactive tout seul, mais
    /// souvent seulement après un redémarrage.
    /// </summary>
    internal static string ConstaterRelais(IReadOnlyCollection<ProduitAntivirus> produits)
    {
        var actifs = produits.Where(p => p.Actif).ToList();
        if (actifs.Any(p => p.EstDefender)) return "L'antivirus de Windows (Defender) est actif : le PC est protégé.";
        return actifs.Count > 0
            ? $"Antivirus actif : {string.Join(", ", actifs.Select(p => p.Nom))}."
            : "Aucun antivirus n'est actif pour l'instant. Redémarrez le PC : Defender prend normalement le relais automatiquement. S'il reste inactif, ouvrez la Sécurité Windows.";
    }
}
