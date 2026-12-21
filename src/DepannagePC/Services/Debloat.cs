using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace DepannagePC.Services;

public sealed class OperationRegistre
{
    public string Action { get; set; } = "Ecrire";   // Ecrire | Supprimer
    public string Ruche { get; set; } = "";
    public string Cle { get; set; } = "";
    public string Nom { get; set; } = "";
    public string? Type { get; set; }
    public string? Valeur { get; set; }
}

public sealed class Reglage
{
    public string Id { get; set; } = "";
    public string Categorie { get; set; } = "";
    public string Nom { get; set; } = "";
    public string CeQueCaFait { get; set; } = "";
    public string CeQueCaChange { get; set; } = "";
    public string Risque { get; set; } = "Faible";
    public string Profil { get; set; } = "";
    public List<OperationRegistre> Operations { get; set; } = new();

    // État d'affichage
    public bool Selectionne { get; set; }
    public bool DejaApplique { get; set; }
    public string Etat => DejaApplique ? "Déjà en place" : "";
    public string ProfilTexte => Debloat.NomProfil(Profil);
    public int Rang => Debloat.RangProfil(Profil);
}

public sealed class Profil
{
    public string Id { get; set; } = "";
    public string Nom { get; set; } = "";
    public string PourQui { get; set; } = "";
    public string CeQueCaFait { get; set; } = "";
    public string CeQueTuRemarqueras { get; set; } = "";
}

public sealed class AppliCatalogue
{
    public string Id { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Profil { get; set; } = "";
    public string CeQueCest { get; set; } = "";
    public string SiTuLaRetires { get; set; } = "";
}

public sealed class AppliInstallee
{
    public required string Id { get; init; }
    public required string Nom { get; init; }
    public required string NomComplet { get; init; }
    public required string Emplacement { get; init; }
    public required string Profil { get; init; }
    public required string CeQueCest { get; init; }
    public required string SiTuLaRetires { get; init; }
    public bool Selectionne { get; set; }
    public string ProfilTexte => Debloat.NomProfil(Profil);
    public int Rang => Debloat.RangProfil(Profil);
}

/// <summary>
/// Débloat : réglages de confidentialité/performance et retrait d'applis préinstallées.
/// Catalogue adapté de Win11Debloat (MIT). Tout passe par l'historique et reste annulable.
/// </summary>
public static class Debloat
{
    private sealed class Catalogue
    {
        public string Source { get; set; } = "";
        public List<Profil> Profils { get; set; } = new();
        public List<Reglage> Reglages { get; set; } = new();
        public List<AppliCatalogue> Applis { get; set; } = new();
    }

    private static readonly Lazy<Catalogue> Donnees = new(() =>
    {
        using var flux = typeof(Debloat).Assembly.GetManifestResourceStream("Debloat.json")
                         ?? throw new InvalidOperationException("Catalogue de débloat introuvable.");
        return JsonSerializer.Deserialize<Catalogue>(flux) ?? new Catalogue();
    });

    public static string Source => Donnees.Value.Source;
    public static IReadOnlyList<Profil> Profils => Donnees.Value.Profils;

    private static readonly string[] Ordre = { "Minimum", "Recommande", "Agressif", "Total" };

    /// <summary>0 = Minimum ... 3 = Total ; 99 = à la carte (hors profils).</summary>
    public static int RangProfil(string id) { var i = Array.IndexOf(Ordre, id); return i < 0 ? 99 : i; }

    public static string NomProfil(string id) =>
        Donnees.Value.Profils.FirstOrDefault(p => p.Id == id)?.Nom ?? "À la carte";

    // ---------- Réglages ----------

    public static List<Reglage> ListerReglages()
    {
        var liste = JsonSerializer.Deserialize<List<Reglage>>(JsonSerializer.Serialize(Donnees.Value.Reglages))!;
        foreach (var r in liste) r.DejaApplique = EstApplique(r);
        return liste.OrderBy(r => r.Rang).ToList();
    }

    private static RegistryHive Ruche(string nom) => Enum.Parse<RegistryHive>(nom);

    private static (object valeur, RegistryValueKind type) Convertir(OperationRegistre op) => op.Type switch
    {
        "DWord" => (unchecked((int)uint.Parse(op.Valeur!)), RegistryValueKind.DWord),
        "QWord" => (long.Parse(op.Valeur!), RegistryValueKind.QWord),
        "Binary" => (Convert.FromHexString(op.Valeur!), RegistryValueKind.Binary),
        _ => (op.Valeur ?? "", RegistryValueKind.String),
    };

    public static bool EstApplique(Reglage r)
    {
        try
        {
            foreach (var op in r.Operations)
            {
                using var racine = RegistryKey.OpenBaseKey(Ruche(op.Ruche), RegistryView.Registry64);
                using var k = racine.OpenSubKey(op.Cle);
                var actuelle = k?.GetValue(op.Nom, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (op.Action == "Supprimer")
                {
                    if (actuelle is not null) return false;
                    continue;
                }
                if (actuelle is null) return false;
                var (voulue, type) = Convertir(op);
                var egal = type switch
                {
                    RegistryValueKind.Binary => actuelle is byte[] b && b.SequenceEqual((byte[])voulue),
                    RegistryValueKind.DWord => Convert.ToInt32(actuelle) == (int)voulue,
                    RegistryValueKind.QWord => Convert.ToInt64(actuelle) == (long)voulue,
                    _ => actuelle.ToString() == voulue.ToString(),
                };
                if (!egal) return false;
            }
            return r.Operations.Count > 0;
        }
        catch { return false; }
    }

    public static void Appliquer(Reglage r)
    {
        var groupe = "debloat:" + r.Id + ":" + Guid.NewGuid().ToString("N")[..8];
        foreach (var op in r.Operations)
        {
            if (op.Action == "Supprimer")
            {
                Historique.SupprimerValeurRegistre("Débloat", r.Nom, Ruche(op.Ruche), op.Cle, op.Nom, groupe);
            }
            else
            {
                var (valeur, type) = Convertir(op);
                Historique.ModifierValeurRegistre("Débloat", r.Nom, Ruche(op.Ruche), op.Cle, op.Nom, valeur, type, groupe);
            }
        }
    }

    // ---------- Applis préinstallées ----------

    private static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    private static async Task<(int code, string sortie)> ExecuterPowerShellAsync(string script)
    {
        var complet = "[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ProgressPreference='SilentlyContinue'; " + script;
        var encode = Convert.ToBase64String(Encoding.Unicode.GetBytes(complet));
        var sortie = new StringBuilder();
        var code = await ExecuteurCommande.ExecuterAsync(PowerShell,
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encode}",
            Encoding.UTF8, l => sortie.AppendLine(l), CancellationToken.None);
        return (code, sortie.ToString());
    }

    private static string Echapper(string texte) => texte.Replace("'", "''");

    public static async Task<List<AppliInstallee>> ListerApplisInstalleesAsync()
    {
        var (_, json) = await ExecuterPowerShellAsync(
            "Get-AppxPackage | Where-Object { -not $_.NonRemovable -and -not $_.IsFramework } | " +
            "Select-Object Name, PackageFullName, InstallLocation | ConvertTo-Json -Compress");
        var debut = json.IndexOfAny(new[] { '[', '{' });
        if (debut < 0) return new();
        using var doc = JsonDocument.Parse(json[debut..]);
        var elements = doc.RootElement.ValueKind == JsonValueKind.Array
            ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };

        var catalogue = Donnees.Value.Applis.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        var resultat = new List<AppliInstallee>();
        foreach (var e in elements)
        {
            var nom = e.GetProperty("Name").GetString() ?? "";
            if (!catalogue.TryGetValue(nom, out var c)) continue;
            resultat.Add(new AppliInstallee
            {
                Id = nom,
                Nom = c.Nom,
                NomComplet = e.GetProperty("PackageFullName").GetString() ?? "",
                Emplacement = e.GetProperty("InstallLocation").GetString() ?? "",
                Profil = c.Profil,
                CeQueCest = c.CeQueCest,
                SiTuLaRetires = c.SiTuLaRetires,
            });
        }
        return resultat.OrderBy(a => a.Rang).ThenBy(a => a.Nom).ToList();
    }

    /// <summary>Retire l'appli pour l'utilisateur courant seulement : les fichiers restent, d'où la réinstallation possible.</summary>
    public static async Task RetirerAppliAsync(AppliInstallee a)
    {
        var (code, sortie) = await ExecuterPowerShellAsync($"Remove-AppxPackage -Package '{Echapper(a.NomComplet)}' -ErrorAction Stop");
        if (code != 0) throw new InvalidOperationException(sortie.Trim());
        Historique.Ajouter(new Changement
        {
            Module = "Débloat",
            Description = "Appli retirée : " + a.Nom,
            Type = Historique.TypeAppliRetiree,
            Donnees = { ["appli"] = a.Id, ["manifeste"] = Path.Combine(a.Emplacement, "AppxManifest.xml") }
        });
    }

    public static async Task ReinstallerAppliAsync(string manifeste)
    {
        if (!File.Exists(manifeste))
            throw new InvalidOperationException("Les fichiers de l'appli ont été nettoyés par Windows : réinstalle-la depuis le Microsoft Store.");
        var (code, sortie) = await ExecuterPowerShellAsync(
            $"Add-AppxPackage -DisableDevelopmentMode -Register '{Echapper(manifeste)}' -ErrorAction Stop");
        if (code != 0) throw new InvalidOperationException(sortie.Trim());
    }
}
