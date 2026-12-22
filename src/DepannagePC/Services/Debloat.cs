using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace DepannagePC.Services;

public sealed class OperationRegistre
{
    public string Action { get; set; } = "Ecrire";   // Ecrire | Supprimer | Bits
    public string Ruche { get; set; } = "";
    public string Cle { get; set; } = "";
    public string Nom { get; set; } = "";
    public string? Type { get; set; }
    public string? Valeur { get; set; }
    /// <summary>Action « Bits » : seuls les bits à 1 du masque (hexa) sont modifiés.</summary>
    public string? Masque { get; set; }
    /// <summary>Ne rien écrire si la clé n'existe pas (ex. un service absent de ce PC).</summary>
    public bool SiCleExiste { get; set; }
}

/// <summary>Ligne à cocher : prévient l'écran quand la coche change, sans redessiner tout le tableau.</summary>
public abstract class LigneCochable : INotifyPropertyChanged
{
    private bool _selectionne;
    public bool Selectionne
    {
        get => _selectionne;
        set
        {
            if (_selectionne == value) return;
            _selectionne = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selectionne)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class Reglage : LigneCochable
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

public sealed class AppliInstallee : LigneCochable
{
    public required string Id { get; init; }
    public required string Nom { get; init; }
    public required string NomComplet { get; init; }
    public required string Emplacement { get; init; }
    public required string Profil { get; init; }
    public required string CeQueCest { get; init; }
    public required string SiTuLaRetires { get; init; }
    public required string Famille { get; init; }
    /// <summary>Livrée avec Windows ou le PC (provisionnée) : réinstallable sans Internet.</summary>
    public required bool Preinstallee { get; init; }
    public string Origine => Preinstallee ? "Fournie avec le PC" : "Installée par l'utilisateur";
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
                         ?? throw new InvalidOperationException("Catalogue d'optimisation introuvable.");
        return JsonSerializer.Deserialize<Catalogue>(flux) ?? new Catalogue();
    });

    public static string Source => Donnees.Value.Source;
    internal static IReadOnlyList<Reglage> ReglagesDuCatalogue => Donnees.Value.Reglages;
    internal static IReadOnlyList<AppliCatalogue> ApplisDuCatalogue => Donnees.Value.Applis;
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

    internal static (object valeur, RegistryValueKind type) Convertir(OperationRegistre op) => op.Type switch
    {
        "DWord" => (unchecked((int)uint.Parse(op.Valeur!)), RegistryValueKind.DWord),
        "QWord" => (long.Parse(op.Valeur!), RegistryValueKind.QWord),
        "Binary" => (Convert.FromHexString(op.Valeur!), RegistryValueKind.Binary),
        "ExpandString" => (op.Valeur ?? "", RegistryValueKind.ExpandString),
        _ => (op.Valeur ?? "", RegistryValueKind.String),
    };

    private static RegistryKey? Ouvrir(OperationRegistre op, bool ecriture = false)
    {
        var (ruche, cle) = Utilisateur.Cibler(Ruche(op.Ruche), op.Cle);
        using var racine = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64);
        return racine.OpenSubKey(cle, ecriture);
    }

    /// <summary>Nouvelle valeur d'une action « Bits » : on ne touche qu'aux bits du masque.</summary>
    internal static byte[] AppliquerBits(byte[] actuelle, OperationRegistre op)
    {
        var masque = Convert.FromHexString(op.Masque!);
        var voulue = Convert.FromHexString(op.Valeur!);
        var resultat = (byte[])actuelle.Clone();
        for (var i = 0; i < Math.Min(resultat.Length, masque.Length); i++)
            resultat[i] = (byte)((resultat[i] & ~masque[i]) | (voulue[i] & masque[i]));
        return resultat;
    }

    public static bool EstApplique(Reglage r)
    {
        try
        {
            var verifiees = 0;
            foreach (var op in r.Operations)
            {
                using var k = Ouvrir(op);
                if (k is null && op.SiCleExiste) continue;
                verifiees++;
                var actuelle = k?.GetValue(op.Nom, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (op.Action == "Supprimer")
                {
                    if (actuelle is not null) return false;
                    continue;
                }
                if (actuelle is null) return false;
                if (op.Action == "Bits")
                {
                    if (actuelle is not byte[] b || !b.SequenceEqual(AppliquerBits(b, op))) return false;
                    continue;
                }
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
            return verifiees > 0 || r.Operations.All(o => o.SiCleExiste);
        }
        catch { return false; }
    }

    public static void Appliquer(Reglage r)
    {
        Historique.VerifierDisponible();
        var groupe = "debloat:" + r.Id + ":" + Guid.NewGuid().ToString("N")[..8];
        foreach (var op in r.Operations)
        {
            if (op.SiCleExiste)
            {
                using var existe = Ouvrir(op);
                if (existe is null) continue;
            }
            if (op.Action == "Supprimer")
            {
                Historique.SupprimerValeurRegistre("Débloat", r.Nom, Ruche(op.Ruche), op.Cle, op.Nom, groupe);
            }
            else if (op.Action == "Bits")
            {
                using var k = Ouvrir(op);
                if (k?.GetValue(op.Nom) is not byte[] actuelle) continue;
                Historique.ModifierValeurRegistre("Débloat", r.Nom, Ruche(op.Ruche), op.Cle, op.Nom,
                    AppliquerBits(actuelle, op), RegistryValueKind.Binary, groupe);
            }
            else
            {
                var (valeur, type) = Convertir(op);
                Historique.ModifierValeurRegistre("Débloat", r.Nom, Ruche(op.Ruche), op.Cle, op.Nom, valeur, type, groupe);
            }
        }
    }

    /// <summary>
    /// Vrai si l'opération figure dans le catalogue. Sert de liste blanche à l'annulation : un
    /// historique trafiqué ne peut pas faire écrire autre chose que ce que l'appli sait écrire.
    /// </summary>
    public static bool EstOperationConnue(RegistryHive ruche, string cle, string nom) =>
        Donnees.Value.Reglages.SelectMany(r => r.Operations)
            .Select(op => (Enum.TryParse<RegistryHive>(op.Ruche, out var h) ? h : (RegistryHive)(-1), op.Cle, op.Nom))
            .Concat(AnciennesOperations)
            .Any(o => o.Item1 == ruche &&
                      string.Equals(o.Item2, cle, StringComparison.OrdinalIgnoreCase) &&
                      string.Equals(o.Item3, nom, StringComparison.OrdinalIgnoreCase));

    /// <summary>Retirées du catalogue depuis la v0.3, mais encore annulables sur les PC déjà optimisés.</summary>
    private static readonly (RegistryHive, string, string)[] AnciennesOperations =
    {
        (RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions"),
        (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\WindowsUpdate\UpdatePolicy\PolicyState", "ExcludeWUDrivers"),
    };

    // ---------- Applis préinstallées ----------

    private static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>
    /// Lance un script PowerShell. Les données (noms de paquets, chemins) ne sont jamais collées
    /// dans le script : elles passent par des variables d'environnement DPC_*, ce qui rend toute
    /// injection impossible, y compris avec des apostrophes typographiques.
    /// </summary>
    private static async Task<(int code, string sortie)> ExecuterPowerShellAsync(string script,
        IReadOnlyDictionary<string, string>? parametres = null)
    {
        var complet = "[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ProgressPreference='SilentlyContinue'; " + script;
        var encode = Convert.ToBase64String(Encoding.Unicode.GetBytes(complet));
        var sortie = new StringBuilder();
        var verrou = new object();
        var code = await ExecuteurCommande.ExecuterAsync(PowerShell,
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encode}",
            Encoding.UTF8, l => { lock (verrou) sortie.AppendLine(l); }, CancellationToken.None, parametres);
        lock (verrou) return (code, sortie.ToString());
    }

    private static string? Texte(JsonElement e, string nom) =>
        e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<JsonElement> Elements(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Array => e.EnumerateArray().ToList(),
        JsonValueKind.Object => new List<JsonElement> { e },
        _ => new List<JsonElement>(),
    };

    /// <summary>Applis du catalogue installées pour le compte de la session, avec leur origine.</summary>
    public static async Task<List<AppliInstallee>> ListerApplisInstalleesAsync()
    {
        var (code, texte) = await ExecuterPowerShellAsync(
            "$a = @(Get-AppxPackage -User $env:DPC_SID | Where-Object { -not $_.NonRemovable -and -not $_.IsFramework } | " +
            "Select-Object Name, PackageFullName, PackageFamilyName, InstallLocation); " +
            "$p = @(Get-AppxProvisionedPackage -Online | Select-Object -ExpandProperty DisplayName); " +
            "@{ Applis = $a; Provisionnees = $p } | ConvertTo-Json -Compress -Depth 4",
            new Dictionary<string, string> { ["DPC_SID"] = Utilisateur.Sid });
        // Le résultat tient sur une ligne. Les avertissements de PowerShell peuvent en ajouter avant ou après.
        var json = texte.Split('\n').FirstOrDefault(l => l.StartsWith('{'))
                   ?? throw new InvalidOperationException($"Windows n'a pas donné la liste des applications (code {code}).");
        using var doc = JsonDocument.Parse(json);
        var provisionnees = doc.RootElement.TryGetProperty("Provisionnees", out var p)
            ? Elements(p).Select(x => x.GetString() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>();

        var catalogue = Donnees.Value.Applis.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        var resultat = new List<AppliInstallee>();
        foreach (var e in doc.RootElement.TryGetProperty("Applis", out var applis) ? Elements(applis) : new())
        {
            var nom = Texte(e, "Name") ?? "";
            if (!catalogue.TryGetValue(nom, out var c)) continue;
            resultat.Add(new AppliInstallee
            {
                Id = nom,
                Nom = c.Nom,
                NomComplet = Texte(e, "PackageFullName") ?? "",
                Famille = Texte(e, "PackageFamilyName") ?? "",
                Emplacement = Texte(e, "InstallLocation") ?? "",
                Preinstallee = provisionnees.Contains(nom),
                Profil = c.Profil,
                CeQueCest = c.CeQueCest,
                SiTuLaRetires = c.SiTuLaRetires,
            });
        }
        return resultat.OrderBy(a => a.Rang).ThenBy(a => a.Nom).ToList();
    }

    /// <summary>
    /// Retire l'appli pour le compte de la session seulement. Une appli livrée avec Windows se
    /// réinstalle hors ligne ; une appli installée depuis le Store se réinstalle depuis le Store.
    /// </summary>
    public static async Task RetirerAppliAsync(AppliInstallee a)
    {
        if (Utilisateur.EstAutreCompte)
            throw new InvalidOperationException(
                $"L'application est installée pour {Utilisateur.Nom}, mais DépannagePC est exécuté avec le compte {Utilisateur.NomCompteExecution}. " +
                "Windows ne permettrait pas de la réinstaller ensuite : ouvrez DépannagePC depuis un compte administrateur de cet utilisateur.");
        Historique.VerifierDisponible();
        var (code, sortie) = await ExecuterPowerShellAsync("Remove-AppxPackage -Package $env:DPC_PAQUET -ErrorAction Stop",
            new Dictionary<string, string> { ["DPC_PAQUET"] = a.NomComplet });
        if (code != 0) throw new InvalidOperationException(sortie.Trim());
        Historique.Ajouter(new Changement
        {
            Module = "Débloat",
            Description = "Application retirée : " + a.Nom,
            Type = Historique.TypeAppliRetiree,
            Donnees =
            {
                ["appli"] = a.Id,
                ["famille"] = a.Famille,
                ["provisionnee"] = a.Preinstallee ? "1" : "0",
                ["manifeste"] = Path.Combine(a.Emplacement, "AppxManifest.xml"),
            }
        });
    }

    private static readonly string DossierWindowsApps =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");

    /// <summary>
    /// Réinstalle une appli retirée : depuis ses fichiers s'ils sont encore là, sinon depuis la
    /// copie livrée avec Windows, sinon en ouvrant sa page dans le Microsoft Store.
    /// </summary>
    public static async Task ReinstallerAppliAsync(Changement c)
    {
        var appli = c.Donnees.GetValueOrDefault("appli") ?? "";
        if (!Donnees.Value.Applis.Any(x => x.Id.Equals(appli, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Application inconnue du catalogue : annulation refusée par sécurité.");
        var manifeste = c.Donnees.GetValueOrDefault("manifeste") ?? "";
        if (!Historique.EstDans(manifeste, DossierWindowsApps) ||
            !Path.GetFileName(manifeste).Equals("AppxManifest.xml", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Emplacement de l'application non fiable : annulation refusée par sécurité.");

        var script =
            "$m = $env:DPC_MANIFESTE; " +
            "if (-not (Test-Path -LiteralPath $m)) { " +
            "  $p = Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -eq $env:DPC_APPLI } | Select-Object -First 1; " +
            "  if ($p) { $m = $p.InstallLocation -replace '%SYSTEMDRIVE%', $env:SystemDrive; " +
            "    if ((Split-Path $m -Leaf) -ne 'AppxManifest.xml') { $m = Join-Path $m 'AppxManifest.xml' } } " +
            "}; " +
            "if (-not (Test-Path -LiteralPath $m)) { Write-Output 'DPC_ABSENT'; exit 3 }; " +
            "Add-AppxPackage -DisableDevelopmentMode -Register $m -ErrorAction Stop";
        var (code, sortie) = await ExecuterPowerShellAsync(script, new Dictionary<string, string>
        {
            ["DPC_MANIFESTE"] = manifeste,
            ["DPC_APPLI"] = appli,
        });
        if (code == 0) return;

        var famille = c.Donnees.GetValueOrDefault("famille");
        if (code == 3 && !string.IsNullOrEmpty(famille) && famille.All(ch => char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-'))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "ms-windows-store://pdp/?PFN=" + famille) { UseShellExecute = true });
            throw new InvalidOperationException("Windows a supprimé les fichiers de l'application : sa page du Microsoft Store vient de s'ouvrir, cliquez sur « Installer ».");
        }
        throw new InvalidOperationException(code == 3
            ? "Windows a supprimé les fichiers de l'application : réinstallez-la depuis le Microsoft Store."
            : sortie.Trim());
    }
}
