using System.IO;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>
/// Réglages nuisibles laissés par des tutoriels ou d'autres « optimiseurs ». La détection ne fait
/// que lire ; chaque correction remet la valeur normale de Windows et passe par l'historique.
/// </summary>
public static class ReglagesSuspects
{
    private const string Module = "Diagnostic";
    private const string CleMaintenance = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance";
    private const string CleFichiers = @"SYSTEM\CurrentControlSet\Control\FileSystem";
    private const string ClePlantages = @"SYSTEM\CurrentControlSet\Control\CrashControl";
    private const string NomPlantages = "CrashDumpEnabled";
    private const string NomMaintenance = "MaintenanceDisabled";
    private const string NomTrim = "DisableDeleteNotification";
    private const string ModeEconomie = "a1841308-3541-4fab-bc81-f71556f20b4a";
    private const string ModeNormal = "381b4222-f694-41f0-9685-ff5bb260df2e";

    /// <summary>
    /// Réglages d'horloge de démarrage. Microsoft les réserve au débogage, et BitLocker les ignore
    /// par défaut : les retirer ne demande pas la clé de récupération.
    /// </summary>
    internal static readonly string[] OptionsHorloge = { "useplatformclock", "useplatformtick", "disabledynamictick" };

    /// <summary>« Non » tel que bcdedit l'affiche selon la langue de Windows.</summary>
    private static readonly string[] Non = { "no", "non", "nein", "nej", "nei", "nee", "não", "nao", "nie", "ne", "off", "false", "0" };

    /// <summary>Les cinq vérifications à la suite. Le diagnostic les lance une par une.</summary>
    internal static async Task<List<ResultatDiagnostic>> DiagnostiquerAsync()
    {
        var resultats = new List<ResultatDiagnostic>();
        foreach (var r in new[] { await HorlogeAsync(), Maintenance(), Trim(), EnregistrementPlantages(), await AlimentationAsync() })
            if (r is not null) resultats.Add(r);
        return resultats;
    }

    // ---------- Horloge (bcdedit) ----------

    internal static async Task<ResultatDiagnostic?> HorlogeAsync()
    {
        var actives = OptionsActives(await SortieAsync("bcdedit.exe", "/enum {current}"));
        if (actives.Count == 0) return null;
        return new(Niveau.Attention, "Horloge de Windows modifiée",
            "Un tutoriel ou un « optimiseur » a forcé un réglage d'horloge réservé au débogage. Il peut causer des saccades et augmenter la consommation.", "Corriger")
        {
            Confirmation = "Remettre l'horloge de Windows en mode automatique ?\n\nConséquence : moins de risques de saccades. Effectif après un redémarrage.",
            Corriger = async () =>
            {
                Historique.VerifierDisponible();
                var groupe = "horloge:" + Guid.NewGuid().ToString("N")[..8];
                foreach (var option in actives)
                {
                    await ExecuterAsync("bcdedit.exe", $"/deletevalue {{current}} {option}");
                    Historique.Ajouter(new Changement
                    {
                        Module = Module, Description = "Horloge de Windows remise en automatique", Groupe = groupe,
                        Type = Historique.TypeOptionDemarrage, Donnees = { ["option"] = option },
                    });
                }
                return "L'horloge est de nouveau gérée par Windows. Redémarrez le PC pour terminer.";
            }
        };
    }

    internal static List<string> OptionsActives(IEnumerable<string> lignes)
    {
        var actives = new List<string>();
        foreach (var ligne in lignes)
        {
            var morceaux = ligne.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (morceaux.Length != 2) continue;
            var option = OptionsHorloge.FirstOrDefault(o => o.Equals(morceaux[0], StringComparison.OrdinalIgnoreCase));
            if (option is not null && !Non.Contains(morceaux[1].Trim().ToLowerInvariant())) actives.Add(option);
        }
        return actives;
    }

    public static async Task AnnulerOptionDemarrageAsync(Changement c)
    {
        var option = OptionsHorloge.FirstOrDefault(o => o == c.Donnees.GetValueOrDefault("option"))
                     ?? throw new InvalidOperationException("Option de démarrage inconnue : annulation refusée par sécurité.");
        await ExecuterAsync("bcdedit.exe", $"/set {{current}} {option} yes");
    }

    // ---------- Registre ----------

    /// <summary>Liste blanche pour l'annulation (voir <see cref="Historique"/>).</summary>
    public static bool EstOperationConnue(RegistryHive ruche, string cle, string nom) =>
        ruche == RegistryHive.LocalMachine &&
        ((cle.Equals(CleMaintenance, StringComparison.OrdinalIgnoreCase) && nom.Equals(NomMaintenance, StringComparison.OrdinalIgnoreCase)) ||
         (cle.Equals(CleFichiers, StringComparison.OrdinalIgnoreCase) && nom.Equals(NomTrim, StringComparison.OrdinalIgnoreCase)) ||
         (cle.Equals(ClePlantages, StringComparison.OrdinalIgnoreCase) && nom.Equals(NomPlantages, StringComparison.OrdinalIgnoreCase)));

    private static bool VautUn(string cle, string nom) => Vaut(cle, nom, 1);

    private static bool Vaut(string cle, string nom, int attendu)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey(cle);
        return k?.GetValue(nom) is int valeur && valeur == attendu;
    }

    internal static ResultatDiagnostic? Maintenance() => !VautUn(CleMaintenance, NomMaintenance) ? null
        : new(Niveau.Attention, "Entretien automatique de Windows désactivé",
            "Windows ne fait plus son entretien (nettoyage, optimisation des disques, vérifications). Le PC peut ralentir avec le temps.", "Corriger")
        {
            Confirmation = "Réactiver l'entretien automatique de Windows ?\n\nConséquence : Windows effectue de nouveau son entretien automatiquement, lorsque le PC n'est pas utilisé.",
            Corriger = () =>
            {
                Historique.SupprimerValeurRegistre(Module, "Entretien automatique de Windows réactivé",
                    RegistryHive.LocalMachine, CleMaintenance, NomMaintenance);
                return Task.FromResult("L'entretien automatique est réactivé.");
            }
        };

    /// <summary>0 : aucun fichier de plantage. 7 : vidage automatique, la valeur d'origine de Windows 10 et 11.</summary>
    internal static ResultatDiagnostic? EnregistrementPlantages() => !Vaut(ClePlantages, NomPlantages, 0) ? null
        : new(Niveau.Attention, "Enregistrement des plantages désactivé",
            "En cas d'écran bleu, Windows ne garde aucun fichier : la cause est alors impossible à retrouver.", "Corriger")
        {
            Confirmation = "Réactiver l'enregistrement des plantages ?\n\nConséquence : au prochain écran bleu, Windows crée un fichier que DépannagePC sait lire. Ce fichier occupe de la place sur le disque. Effectif après un redémarrage.",
            Corriger = () =>
            {
                Historique.ModifierValeurRegistre(Module, "Enregistrement des plantages réactivé", RegistryHive.LocalMachine, ClePlantages, NomPlantages, 7, RegistryValueKind.DWord);
                return Task.FromResult("L'enregistrement des plantages est réactivé. Redémarrez le PC pour terminer.");
            }
        };

    internal static ResultatDiagnostic? Trim() => !VautUn(CleFichiers, NomTrim) ? null
        : new(Niveau.Attention, "Entretien du SSD désactivé (TRIM)",
            "Si ce PC a un SSD, il ralentit et s'use plus vite sans le TRIM. Avec un disque dur classique, c'est sans effet.", "Corriger")
        {
            Confirmation = "Réactiver le TRIM ?\n\nConséquence : le SSD conserve sa vitesse dans le temps. Vos fichiers ne sont pas modifiés. Effectif après un redémarrage.",
            Corriger = () =>
            {
                Historique.ModifierValeurRegistre(Module, "Entretien du SSD (TRIM) réactivé",
                    RegistryHive.LocalMachine, CleFichiers, NomTrim, 0, RegistryValueKind.DWord);
                return Task.FromResult("Le TRIM est réactivé. Redémarrez le PC pour terminer.");
            }
        };

    // ---------- Mode d'alimentation ----------

    internal static async Task<ResultatDiagnostic?> AlimentationAsync()
    {
        // Sur un portable, le mode économie peut être un choix : on n'en parle que sur un PC fixe.
        if (SanteMateriel.BatteriePresente()) return null;
        if (LireMode(await SortieAsync("powercfg.exe", "/getactivescheme")) != Guid.Parse(ModeEconomie)) return null;
        return new(Niveau.Attention, "PC fixe limité par le mode économie d'énergie",
            "Le processeur n'atteint pas sa vitesse maximale alors que le PC est branché en permanence.", "Corriger")
        {
            Confirmation = "Passer en mode d'alimentation « Utilisation normale » ?\n\nConséquence : le processeur accélère quand il le faut et ralentit au repos.",
            Corriger = async () =>
            {
                Historique.VerifierDisponible();
                await ExecuterAsync("powercfg.exe", "/setactive " + ModeNormal);
                Historique.Ajouter(new Changement
                {
                    Module = Module, Description = "Mode d'alimentation : économie d'énergie remplacé par utilisation normale",
                    Type = Historique.TypeModeAlimentation, Donnees = { ["ancien"] = ModeEconomie },
                });
                return "Le PC utilise maintenant le mode normal.";
            }
        };
    }

    internal static Guid? LireMode(IEnumerable<string> lignes)
    {
        foreach (var morceau in lignes.SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            if (Guid.TryParseExact(morceau, "D", out var mode)) return mode;
        return null;
    }

    public static async Task AnnulerModeAlimentationAsync(Changement c, bool forcer)
    {
        if (c.Donnees.GetValueOrDefault("ancien") != ModeEconomie)
            throw new InvalidOperationException("Mode d'alimentation inconnu : annulation refusée par sécurité.");
        if (!forcer && LireMode(await SortieAsync("powercfg.exe", "/getactivescheme")) != Guid.Parse(ModeNormal))
            throw new ConflitAnnulationException($"« {c.Description} » : le mode d'alimentation a été changé depuis.");
        await ExecuterAsync("powercfg.exe", "/setactive " + ModeEconomie);
    }

    // ---------- Commandes système ----------

    private static async Task<List<string>> SortieAsync(string programme, string arguments)
    {
        var lignes = new List<string>();
        var code = await ExecuteurCommande.ExecuterAsync(Path.Combine(Environment.SystemDirectory, programme), arguments,
            ExecuteurCommande.EncodageOem, l => { lock (lignes) lignes.Add(l); }, CancellationToken.None);
        if (code != 0) throw new InvalidOperationException($"{programme} a répondu : {string.Join(" ", lignes)} (code {code}).");
        return lignes;
    }

    private static Task ExecuterAsync(string programme, string arguments) => SortieAsync(programme, arguments);
}
