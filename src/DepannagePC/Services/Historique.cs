using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>Un changement fait par l'appli, avec tout ce qu'il faut pour l'annuler.</summary>
public sealed class Changement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Date { get; set; } = DateTime.Now;
    public string Module { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Les changements d'un même groupe (ex. un réglage de débloat) s'annulent ensemble.</summary>
    public string? Groupe { get; set; }
    public string Type { get; set; } = "";
    public Dictionary<string, string?> Donnees { get; set; } = new();
    public bool Annule { get; set; }
    public DateTime? DateAnnulation { get; set; }

    public string DateTexte => Date.ToString("dd/MM/yyyy HH:mm");
    public string Etat => Annule ? $"Annulé le {DateAnnulation:dd/MM HH:mm}" : "Actif";
}

/// <summary>
/// Historique persistant des changements (survit au redémarrage), stocké par machine dans
/// %ProgramData%\DepannagePC. Chaque entrée peut être annulée, une par une ou toutes d'un coup.
/// </summary>
public static class Historique
{
    public const string TypeValeurRegistre = "ValeurRegistre";
    public const string TypeCleRegistreSupprimee = "CleRegistreSupprimee";
    public const string TypeAppliRetiree = "AppliRetiree";

    private static readonly object Verrou = new();
    private static readonly JsonSerializerOptions OptionsJson = new() { WriteIndented = true };

    public static string Dossier { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DepannagePC");
    private static string Fichier => Path.Combine(Dossier, "historique.json");
    public static string DossierSauvegardes => Path.Combine(Dossier, "Sauvegardes");

    public static event Action? Modifie;

    public static List<Changement> Lire()
    {
        lock (Verrou)
        {
            try
            {
                return File.Exists(Fichier)
                    ? JsonSerializer.Deserialize<List<Changement>>(File.ReadAllText(Fichier)) ?? new()
                    : new();
            }
            catch (Exception ex)
            {
                Journal.Ecrire("Historique illisible : " + ex.Message);
                return new();
            }
        }
    }

    private static void Sauver(List<Changement> liste)
    {
        Directory.CreateDirectory(Dossier);
        var temporaire = Fichier + ".tmp";
        File.WriteAllText(temporaire, JsonSerializer.Serialize(liste, OptionsJson));
        File.Move(temporaire, Fichier, overwrite: true);
    }

    internal static void Ajouter(Changement c)
    {
        lock (Verrou)
        {
            var liste = Lire();
            liste.Add(c);
            Sauver(liste);
        }
        Journal.Ecrire($"[{c.Module}] {c.Description}");
        Modifie?.Invoke();
    }

    // ---------- Registre : valeur ----------

    /// <summary>
    /// Écrit une valeur de registre après avoir mémorisé l'ancienne (ou son absence).
    /// Si la valeur est déjà celle voulue, rien n'est fait ni enregistré.
    /// </summary>
    public static void ModifierValeurRegistre(string module, string description, RegistryHive ruche,
        string cle, string nom, object nouvelleValeur, RegistryValueKind type, string? groupe = null)
    {
        using var racine = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);
        using var k = racine.CreateSubKey(cle, writable: true);
        var ancienne = k.GetValue(nom, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        var ancienType = ancienne is null ? (RegistryValueKind?)null : k.GetValueKind(nom);

        if (ancienne is not null && ancienType == type && Serialiser(ancienne, type) == Serialiser(nouvelleValeur, type))
            return;

        k.SetValue(nom, nouvelleValeur, type);
        Ajouter(new Changement
        {
            Module = module,
            Description = description,
            Type = TypeValeurRegistre,
            Groupe = groupe,
            Donnees =
            {
                ["ruche"] = ruche.ToString(),
                ["cle"] = cle,
                ["nom"] = nom,
                ["ancienType"] = ancienType?.ToString(),
                ["ancienneValeur"] = ancienne is null ? null : Serialiser(ancienne, ancienType!.Value),
            }
        });
    }

    /// <summary>Supprime une valeur de registre après avoir mémorisé son contenu.</summary>
    public static void SupprimerValeurRegistre(string module, string description, RegistryHive ruche,
        string cle, string nom, string? groupe = null)
    {
        using var racine = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);
        using var k = racine.OpenSubKey(cle, writable: true);
        var ancienne = k?.GetValue(nom, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (k is null || ancienne is null) return;
        var ancienType = k.GetValueKind(nom);
        k.DeleteValue(nom, throwOnMissingValue: false);
        Ajouter(new Changement
        {
            Module = module,
            Description = description,
            Type = TypeValeurRegistre,
            Groupe = groupe,
            Donnees =
            {
                ["ruche"] = ruche.ToString(),
                ["cle"] = cle,
                ["nom"] = nom,
                ["ancienType"] = ancienType.ToString(),
                ["ancienneValeur"] = Serialiser(ancienne, ancienType),
            }
        });
    }

    // ---------- Registre : clé supprimée (avec export .reg) ----------

    /// <summary>Exporte la clé en .reg, puis la supprime. L'annulation réimporte le .reg.</summary>
    public static async Task SupprimerCleRegistreAsync(string module, string description, string cheminComplet)
    {
        Directory.CreateDirectory(DossierSauvegardes);
        var fichierReg = Path.Combine(DossierSauvegardes, $"{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.reg");
        var code = await ExecuterReg($"export \"{cheminComplet}\" \"{fichierReg}\" /y");
        if (code != 0 || !File.Exists(fichierReg))
            throw new InvalidOperationException("Sauvegarde impossible, la clé n'a pas été supprimée.");
        code = await ExecuterReg($"delete \"{cheminComplet}\" /f");
        if (code != 0)
            throw new InvalidOperationException($"Suppression refusée par Windows (code {code}).");
        Ajouter(new Changement
        {
            Module = module,
            Description = description,
            Type = TypeCleRegistreSupprimee,
            Donnees = { ["cle"] = cheminComplet, ["sauvegarde"] = fichierReg }
        });
    }

    private static Task<int> ExecuterReg(string arguments) =>
        ExecuteurCommande.ExecuterAsync(Path.Combine(Environment.SystemDirectory, "reg.exe"), arguments,
            ExecuteurCommande.EncodageOem, _ => { }, CancellationToken.None);

    // ---------- Annulation ----------

    /// <summary>Annule ce changement et tous ceux du même groupe.</summary>
    public static async Task AnnulerGroupeAsync(Guid id)
    {
        var liste = Lire();
        var c = liste.FirstOrDefault(x => x.Id == id);
        if (c is null) return;
        var cibles = c.Groupe is null ? new List<Changement> { c }
            : liste.Where(x => x.Groupe == c.Groupe && !x.Annule).OrderByDescending(x => x.Date).ToList();
        foreach (var x in cibles) await AnnulerAsync(x.Id);
    }

    public static async Task AnnulerAsync(Guid id)
    {
        Changement? c;
        lock (Verrou) c = Lire().FirstOrDefault(x => x.Id == id);
        if (c is null || c.Annule) return;

        switch (c.Type)
        {
            case TypeValeurRegistre:
                AnnulerValeurRegistre(c);
                break;
            case TypeCleRegistreSupprimee:
                var code = await ExecuterReg($"import \"{c.Donnees["sauvegarde"]}\"");
                if (code != 0) throw new InvalidOperationException($"Réimport du registre refusé (code {code}).");
                break;
            case TypeAppliRetiree:
                await Debloat.ReinstallerAppliAsync(c.Donnees["manifeste"]!);
                break;
            default:
                throw new NotSupportedException($"Type de changement inconnu : {c.Type}");
        }

        lock (Verrou)
        {
            var liste = Lire();
            var cible = liste.First(x => x.Id == id);
            cible.Annule = true;
            cible.DateAnnulation = DateTime.Now;
            Sauver(liste);
        }
        Journal.Ecrire($"ANNULÉ : [{c.Module}] {c.Description}");
        Modifie?.Invoke();
    }

    /// <summary>Annule tous les changements actifs, du plus récent au plus ancien.</summary>
    public static async Task<List<string>> AnnulerToutAsync()
    {
        var erreurs = new List<string>();
        foreach (var c in Lire().Where(x => !x.Annule).OrderByDescending(x => x.Date).ToList())
        {
            try { await AnnulerAsync(c.Id); }
            catch (Exception ex) { erreurs.Add($"{c.Description} : {ex.Message}"); }
        }
        return erreurs;
    }

    private static void AnnulerValeurRegistre(Changement c)
    {
        var ruche = Enum.Parse<RegistryHive>(c.Donnees["ruche"]!);
        using var racine = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);
        using var k = racine.CreateSubKey(c.Donnees["cle"]!, writable: true);
        var nom = c.Donnees["nom"]!;
        if (c.Donnees["ancienType"] is not { } typeTexte)
        {
            k.DeleteValue(nom, throwOnMissingValue: false);
            return;
        }
        var type = Enum.Parse<RegistryValueKind>(typeTexte);
        k.SetValue(nom, Deserialiser(c.Donnees["ancienneValeur"]!, type), type);
    }

    // ---------- Sérialisation des valeurs de registre ----------

    private static string Serialiser(object valeur, RegistryValueKind type) => type switch
    {
        RegistryValueKind.Binary => Convert.ToBase64String((byte[])valeur),
        RegistryValueKind.MultiString => JsonSerializer.Serialize((string[])valeur),
        RegistryValueKind.DWord => Convert.ToInt32(valeur).ToString(),
        RegistryValueKind.QWord => Convert.ToInt64(valeur).ToString(),
        _ => valeur.ToString() ?? ""
    };

    private static object Deserialiser(string texte, RegistryValueKind type) => type switch
    {
        RegistryValueKind.Binary => Convert.FromBase64String(texte),
        RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(texte) ?? Array.Empty<string>(),
        RegistryValueKind.DWord => int.Parse(texte),
        RegistryValueKind.QWord => long.Parse(texte),
        _ => texte
    };
}
