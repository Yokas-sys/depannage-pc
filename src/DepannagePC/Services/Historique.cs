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
    /// <summary>Une désinstallation ne s'annule pas : elle ne compte ni dans « Annuler » ni dans « Tout annuler ».</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Annulable => Type != Historique.TypeLogicielRetire;
    public string Etat => !Annulable ? "À réinstaller manuellement" : Annule ? $"Annulé le {DateAnnulation:dd/MM HH:mm}" : "Actif";
}

/// <summary>La valeur a été modifiée depuis par Windows, l'utilisateur ou un autre réglage.</summary>
public sealed class ConflitAnnulationException(string message) : Exception(message);

/// <summary>Le fichier d'historique est illisible : on refuse d'écrire par-dessus.</summary>
public sealed class HistoriqueIndisponibleException(string message) : Exception(message);

/// <summary>
/// Historique persistant des changements (survit au redémarrage), stocké par machine dans
/// %ProgramData%\DepannagePC, dossier réservé aux administrateurs. Chaque entrée peut être
/// annulée, une par une ou toutes d'un coup.
/// </summary>
public static class Historique
{
    public const string TypeValeurRegistre = "ValeurRegistre";
    public const string TypeCleRegistreSupprimee = "CleRegistreSupprimee";
    public const string TypeAppliRetiree = "AppliRetiree";
    public const string TypePiloteInstalle = "PiloteInstalle";
    public const string TypeOptionDemarrage = "OptionDemarrage";
    public const string TypeModeAlimentation = "ModeAlimentation";
    public const string TypeDns = "Dns";
    public const string TypeFichierHosts = "FichierHosts";
    public const string TypeReceptionReseau = "ReceptionReseau";
    public const string TypeVeilleReseau = "VeilleReseau";
    public const string TypeServiceVentilateurs = "ServiceVentilateurs";
    public const string TypeLogicielInstalle = "LogicielInstalle";
    /// <summary>Gardé pour mémoire : l'appli ne sait pas réinstaller un logiciel, elle ouvre le site de l'éditeur.</summary>
    public const string TypeLogicielRetire = "LogicielRetire";

    private static readonly object Verrou = new();
    private static readonly JsonSerializerOptions OptionsJson = new() { WriteIndented = true };

    /// <summary>Modifiable par les tests uniquement.</summary>
    internal static string Dossier { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DepannagePC");
    /// <summary>Les tests tournent sans droits admin dans un dossier temporaire.</summary>
    internal static bool ProtegerDossier { get; set; } = true;
    /// <summary>Liste blanche des opérations que l'annulation accepte d'exécuter.</summary>
    internal static Func<RegistryHive, string, string, bool> OperationAutorisee { get; set; } = OperationConnue;
    internal static void RetablirListeBlanche() => OperationAutorisee = OperationConnue;

    private static string Fichier => Path.Combine(Dossier, "historique.json");
    public static string DossierSauvegardes => Path.Combine(Dossier, "Sauvegardes");
    public static string DossierAffiche => Dossier;

    private static bool _protege;

    public static event Action? Modifie;

    /// <summary>Message à afficher quand l'historique est illisible, sinon null.</summary>
    public static string? Probleme { get; private set; }

    internal static void Preparer()
    {
        lock (Verrou)
        {
            if (_protege || !ProtegerDossier) { Directory.CreateDirectory(Dossier); return; }
            DossierProtege.Securiser(Dossier);
            _protege = true;
        }
    }

    /// <summary>Lecture pour l'affichage : ne lève pas d'exception.</summary>
    public static List<Changement> Lire()
    {
        try { return Charger(); }
        catch (Exception ex) { Probleme = ex.Message; return new(); }
    }

    /// <summary>
    /// Lecture stricte. Un fichier abîmé est copié à côté et bloque toute écriture, pour ne jamais
    /// effacer les informations d'annulation qu'il contient encore.
    /// </summary>
    private static List<Changement> Charger()
    {
        lock (Verrou)
        {
            Preparer();
            if (!File.Exists(Fichier)) { Probleme = null; return new(); }
            if (ProtegerDossier && !DossierProtege.FichierDeConfiance(Fichier))
                throw Indisponible("L'historique n'a pas été écrit par DépannagePC : il est ignoré par sécurité.");
            try
            {
                var liste = JsonSerializer.Deserialize<List<Changement>>(File.ReadAllText(Fichier)) ?? new();
                Probleme = null;
                return liste;
            }
            catch (JsonException ex)
            {
                var copie = Path.Combine(Dossier, $"historique.corrompu-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                if (!Directory.EnumerateFiles(Dossier, "historique.corrompu-*.json").Any()) File.Copy(Fichier, copie);
                Journal.Ecrire("Historique illisible : " + ex.Message);
                throw Indisponible(
                    "L'historique est endommagé. Aucune modification n'est possible tant qu'il n'est pas réparé, afin de ne pas perdre les annulations. " +
                    $"Une copie a été conservée dans {Dossier}. Pour créer un nouvel historique, supprimez historique.json dans ce dossier.");
            }
        }
    }

    private static HistoriqueIndisponibleException Indisponible(string message)
    {
        Probleme = message;
        return new HistoriqueIndisponibleException(message);
    }

    /// <summary>À appeler avant de modifier le PC : refuse si l'historique ne peut pas enregistrer le changement.</summary>
    public static void VerifierDisponible() => Charger();

    private static void Sauver(List<Changement> liste) => EcrireFichier(Fichier, liste);

    /// <summary>Écrit un fichier de l'appli en une fois : une coupure de courant laisse l'ancien intact.</summary>
    internal static void EcrireFichier<T>(string fichier, T contenu)
    {
        Preparer();
        // Nom imprévisible et création exclusive : personne ne peut préparer le fichier à l'avance.
        var temporaire = Path.Combine(Dossier, $"{Path.GetFileNameWithoutExtension(fichier)}.{Guid.NewGuid():N}.tmp");
        using (var flux = new FileStream(temporaire, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            JsonSerializer.Serialize(flux, contenu, OptionsJson);
        File.Move(temporaire, fichier, overwrite: true);
    }

    internal static void Ajouter(Changement c)
    {
        lock (Verrou)
        {
            var liste = Charger();
            liste.Add(c);
            Sauver(liste);
        }
        Journal.Ecrire($"[{c.Module}] {c.Description}");
        Modifie?.Invoke();
    }

    // ---------- Registre : valeur ----------

    /// <summary>
    /// Écrit une valeur de registre après avoir mémorisé l'ancienne (ou son absence), la nouvelle
    /// et les clés créées pour l'occasion. Si la valeur est déjà celle voulue, rien n'est fait.
    /// La ruche CurrentUser vise le compte de la session (voir <see cref="Utilisateur"/>).
    /// </summary>
    public static void ModifierValeurRegistre(string module, string description, RegistryHive ruche,
        string cle, string nom, object nouvelleValeur, RegistryValueKind type, string? groupe = null)
    {
        (ruche, cle) = Utilisateur.Cibler(ruche, cle);
        VerifierDisponible();
        using var racine = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);
        var cleCreee = PremiereCleAbsente(racine, cle);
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
                ["nouveauType"] = type.ToString(),
                ["nouvelleValeur"] = Serialiser(nouvelleValeur, type),
                ["cleCreee"] = cleCreee,
            }
        });
    }

    /// <summary>Supprime une valeur de registre après avoir mémorisé son contenu.</summary>
    public static void SupprimerValeurRegistre(string module, string description, RegistryHive ruche,
        string cle, string nom, string? groupe = null)
    {
        (ruche, cle) = Utilisateur.Cibler(ruche, cle);
        VerifierDisponible();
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
                ["nouveauType"] = null,
                ["nouvelleValeur"] = null,
            }
        });
    }

    /// <summary>Chemin de la première clé qui n'existe pas encore sur le chemin, ou null si tout existe.</summary>
    private static string? PremiereCleAbsente(RegistryKey racine, string cle)
    {
        var morceaux = cle.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 1; i <= morceaux.Length; i++)
        {
            var chemin = string.Join('\\', morceaux[..i]);
            using var k = racine.OpenSubKey(chemin);
            if (k is null) return chemin;
        }
        return null;
    }

    // ---------- Registre : clé supprimée (avec export .reg) ----------

    /// <summary>Exporte la clé en .reg, puis la supprime. L'annulation réimporte le .reg.</summary>
    public static async Task SupprimerCleRegistreAsync(string module, string description, string cheminComplet, string? groupe = null)
    {
        VerifierDisponible();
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
            Groupe = groupe,
            Donnees = { ["cle"] = cheminComplet, ["sauvegarde"] = fichierReg }
        });
    }

    private static Task<int> ExecuterReg(string arguments) =>
        ExecuteurCommande.ExecuterAsync(Path.Combine(Environment.SystemDirectory, "reg.exe"), arguments,
            ExecuteurCommande.EncodageOem, _ => { }, CancellationToken.None);

    // ---------- Annulation ----------

    /// <summary>
    /// Annule ce changement et tous ceux du même groupe, du plus récent au plus ancien. Une erreur
    /// sur une étape n'arrête pas les autres ; les erreurs sont regroupées à la fin.
    /// </summary>
    public static async Task AnnulerGroupeAsync(Guid id, bool forcer = false)
    {
        var liste = Charger();
        var c = liste.FirstOrDefault(x => x.Id == id);
        if (c is null) return;
        var cibles = c.Groupe is null ? new List<Changement> { c }
            : liste.Where(x => x.Groupe == c.Groupe && !x.Annule).Reverse().ToList();
        var conflits = new List<string>();
        var erreurs = new List<string>();
        foreach (var x in cibles)
        {
            try { await AnnulerAsync(x.Id, forcer); }
            catch (ConflitAnnulationException ex) { conflits.Add(ex.Message); }
            catch (Exception ex) { erreurs.Add(ex.Message); }
        }
        if (erreurs.Count > 0) throw new InvalidOperationException(string.Join("\n", erreurs.Concat(conflits)));
        if (conflits.Count > 0) throw new ConflitAnnulationException(string.Join("\n", conflits));
    }

    public static async Task AnnulerAsync(Guid id, bool forcer = false)
    {
        var c = Charger().FirstOrDefault(x => x.Id == id);
        if (c is null || c.Annule || !c.Annulable) return;

        switch (c.Type)
        {
            case TypeValeurRegistre:
                AnnulerValeurRegistre(c, forcer);
                break;
            case TypeCleRegistreSupprimee:
                var code = await ExecuterReg($"import \"{SauvegardeFiable(c, ".reg")}\"");
                if (code != 0) throw new InvalidOperationException($"Réimport du registre refusé (code {code}).");
                break;
            case TypeAppliRetiree:
                await Debloat.ReinstallerAppliAsync(c);
                break;
            case TypePiloteInstalle:
                // Seul PawnIO peut être installé par l'appli : l'annulation n'exécute rien qui vienne du fichier.
                await PiloteCapteurs.DesinstallerAsync();
                break;
            case TypeOptionDemarrage:
                await ReglagesSuspects.AnnulerOptionDemarrageAsync(c);
                break;
            case TypeModeAlimentation:
                await ReglagesSuspects.AnnulerModeAlimentationAsync(c, forcer);
                break;
            case TypeDns:
                await ServeurDns.AnnulerAsync(c, forcer);
                break;
            case TypeFichierHosts:
                await ReglagesReseau.AnnulerHostsAsync(c, forcer);
                break;
            case TypeReceptionReseau:
                await ReglagesReseau.AnnulerReceptionAsync(c, forcer);
                break;
            case TypeVeilleReseau:
                await Task.Run(() => ReparationReseau.AnnulerVeille(c));
                break;
            case TypeServiceVentilateurs:
                await InstallationVentilateurs.RetirerAsync();
                break;
            case TypeLogicielInstalle:
                await LogicielsProposes.DesinstallerAsync(c);
                break;
            default:
                throw new NotSupportedException($"Type de changement inconnu : {c.Type}");
        }

        lock (Verrou)
        {
            var liste = Charger();
            var cible = liste.First(x => x.Id == id);
            cible.Annule = true;
            cible.DateAnnulation = DateTime.Now;
            Sauver(liste);
        }
        Journal.Ecrire($"ANNULÉ : [{c.Module}] {c.Description}");
        Modifie?.Invoke();
    }

    /// <summary>Chemin d'une copie faite par l'appli, après avoir vérifié qu'elle vient bien de son dossier protégé.</summary>
    internal static string SauvegardeFiable(Changement c, string extension)
    {
        var fichier = c.Donnees.GetValueOrDefault("sauvegarde") ?? "";
        if (!EstDans(fichier, DossierSauvegardes) || !fichier.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
            || fichier.Contains('"') || (ProtegerDossier && !DossierProtege.FichierDeConfiance(fichier)))
            throw new InvalidOperationException("Sauvegarde absente ou non fiable : annulation refusée.");
        return fichier;
    }

    public sealed record ResultatAnnulation(List<string> Erreurs, List<Changement> Conflits);

    /// <summary>
    /// Annule tous les changements actifs, du plus récent au plus ancien. Ceux dont la valeur a
    /// changé depuis sont laissés de côté et renvoyés, pour que l'utilisateur décide.
    /// </summary>
    public static async Task<ResultatAnnulation> AnnulerToutAsync(bool forcer = false)
    {
        var resultat = new ResultatAnnulation(new(), new());
        var actifs = Charger().Where(x => !x.Annule && x.Annulable).Reverse().ToList();
        foreach (var c in actifs)
        {
            try { await AnnulerAsync(c.Id, forcer); }
            catch (ConflitAnnulationException) { resultat.Conflits.Add(c); }
            catch (Exception ex) { resultat.Erreurs.Add($"{c.Description} : {ex.Message}"); }
        }
        return resultat;
    }

    private static void AnnulerValeurRegistre(Changement c, bool forcer)
    {
        if (!Enum.TryParse<RegistryHive>(c.Donnees.GetValueOrDefault("ruche"), out var ruche))
            throw new InvalidOperationException("Ruche inconnue : annulation refusée.");
        var cle = c.Donnees.GetValueOrDefault("cle") ?? "";
        var nom = c.Donnees.GetValueOrDefault("nom") ?? "";
        if (!OperationAutorisee(ruche, cle, nom))
            throw new InvalidOperationException($"Clé non prévue par DépannagePC ({cle}\\{nom}) : annulation refusée par sécurité.");

        using var racine = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);

        // La valeur doit être celle que DépannagePC a écrite ; sinon quelqu'un l'a changée depuis.
        if (!forcer && c.Donnees.ContainsKey("nouvelleValeur"))
        {
            using var lecture = racine.OpenSubKey(cle);
            var actuelle = lecture?.GetValue(nom, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            var attendue = c.Donnees["nouvelleValeur"];
            var actuelleTexte = actuelle is null ? null : Serialiser(actuelle, lecture!.GetValueKind(nom));
            if (actuelleTexte != attendue)
                throw new ConflitAnnulationException($"« {c.Description} » : la valeur a été modifiée depuis (par Windows, par l'utilisateur ou par un autre réglage).");
        }

        if (c.Donnees["ancienType"] is not { } typeTexte)
        {
            using var k = racine.OpenSubKey(cle, writable: true);
            k?.DeleteValue(nom, throwOnMissingValue: false);
        }
        else
        {
            using var k = racine.CreateSubKey(cle, writable: true);
            var type = Enum.Parse<RegistryValueKind>(typeTexte);
            k.SetValue(nom, Deserialiser(c.Donnees["ancienneValeur"]!, type), type == RegistryValueKind.Unknown ? RegistryValueKind.Binary : type);
        }

        if (c.Donnees.GetValueOrDefault("cleCreee") is { } cleCreee)
            SupprimerClesVides(racine, cle, cleCreee);
    }

    /// <summary>Supprime, de la plus profonde à <paramref name="jusqua"/>, les clés devenues vides que l'appli avait créées.</summary>
    private static void SupprimerClesVides(RegistryKey racine, string cle, string jusqua)
    {
        if (!cle.Equals(jusqua, StringComparison.OrdinalIgnoreCase) &&
            !cle.StartsWith(jusqua + "\\", StringComparison.OrdinalIgnoreCase)) return;
        var courante = cle;
        while (courante.Length >= jusqua.Length)
        {
            using (var k = racine.OpenSubKey(courante))
            {
                if (k is null) { }
                else if (k.ValueCount > 0 || k.SubKeyCount > 0) return;
                else racine.DeleteSubKey(courante, throwOnMissingSubKey: false);
            }
            var i = courante.LastIndexOf('\\');
            if (i < 0) return;
            courante = courante[..i];
        }
    }

    // ---------- Validation ----------

    /// <summary>
    /// N'accepte que des clés que l'appli sait écrire : le catalogue de débloat, les corrections du
    /// diagnostic, la réparation de Windows Update, les réglages réseau, les restes de logiciels et les interrupteurs du démarrage (StartupApproved et tâches des applis du Store). Les clés utilisateur passent par HKEY_USERS\&lt;SID&gt;.
    /// </summary>
    private static bool OperationConnue(RegistryHive ruche, string cle, string nom)
    {
        if (ruche == RegistryHive.Users)
        {
            var i = cle.IndexOf('\\');
            if (i <= 0 || !cle.StartsWith("S-1-5-", StringComparison.OrdinalIgnoreCase)) return false;
            var reste = cle[(i + 1)..];
            if (Demarrage.EstTacheStore(cle, nom) || RestesRegistre.EstOperationConnue(ruche, cle, nom)) return true;
            if (Demarrage.EstCleApprouve(reste) || Debloat.EstOperationConnue(RegistryHive.CurrentUser, reste, nom)
                || ReglagesReseau.EstOperationConnue(RegistryHive.CurrentUser, reste, nom)) return true;
        }
        if (ruche == RegistryHive.CurrentUser && Demarrage.EstCleApprouve(cle)) return true;
        if (ruche == RegistryHive.LocalMachine && Demarrage.EstCleApprouve(cle)) return true;
        return Debloat.EstOperationConnue(ruche, cle, nom) || ReglagesSuspects.EstOperationConnue(ruche, cle, nom)
               || ReparationWindowsUpdate.EstOperationConnue(ruche, cle, nom) || ReglagesReseau.EstOperationConnue(ruche, cle, nom)
               || RestesRegistre.EstOperationConnue(ruche, cle, nom);
    }

    internal static bool EstDans(string chemin, string dossier)
    {
        try
        {
            var complet = Path.GetFullPath(chemin);
            var base_ = Path.GetFullPath(dossier).TrimEnd('\\') + "\\";
            return complet.StartsWith(base_, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // ---------- Sérialisation des valeurs de registre ----------

    internal static string Serialiser(object valeur, RegistryValueKind type) => valeur switch
    {
        byte[] octets => Convert.ToBase64String(octets),
        string[] lignes => JsonSerializer.Serialize(lignes),
        _ => type switch
        {
            RegistryValueKind.DWord => Convert.ToInt32(valeur).ToString(),
            RegistryValueKind.QWord => Convert.ToInt64(valeur).ToString(),
            _ => valeur.ToString() ?? ""
        }
    };

    internal static object Deserialiser(string texte, RegistryValueKind type) => type switch
    {
        RegistryValueKind.Binary or RegistryValueKind.None or RegistryValueKind.Unknown => Convert.FromBase64String(texte),
        RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(texte) ?? Array.Empty<string>(),
        RegistryValueKind.DWord => int.Parse(texte),
        RegistryValueKind.QWord => long.Parse(texte),
        _ => texte
    };
}
