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

    public static async Task<List<ResultatDiagnostic>> DiagnostiquerAsync()
    {
        var resultats = new List<ResultatDiagnostic>();
        await Ajouter(HorlogeAsync);
        await Ajouter(() => Task.FromResult(Maintenance()));
        await Ajouter(() => Task.FromResult(Trim()));
        await Ajouter(AlimentationAsync);
        return resultats;

        async Task Ajouter(Func<Task<ResultatDiagnostic?>> verification)
        {
            try { if (await verification() is { } r) resultats.Add(r); }
            catch (Exception ex) { Journal.Ecrire("Réglages suspects : " + ex.Message); }
        }
    }

    // ---------- Horloge (bcdedit) ----------

    private static async Task<ResultatDiagnostic?> HorlogeAsync()
    {
        var actives = OptionsActives(await SortieAsync("bcdedit.exe", "/enum {current}"));
        if (actives.Count == 0) return null;
        return new(Niveau.Attention, "Horloge de Windows modifiée",
            "Un tutoriel ou un « optimiseur » a forcé un réglage d'horloge réservé au débogage. Il peut causer des saccades et consommer plus.", "Corriger")
        {
            Confirmation = "Remettre l'horloge de Windows en mode automatique ?\n\nCe que ça change : moins de risques de saccades. Effectif après un redémarrage.",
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
                return "L'horloge est de nouveau gérée par Windows. Redémarre le PC pour terminer.";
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
         (cle.Equals(CleFichiers, StringComparison.OrdinalIgnoreCase) && nom.Equals(NomTrim, StringComparison.OrdinalIgnoreCase)));

    private static bool VautUn(string cle, string nom)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey(cle);
        return k?.GetValue(nom) is int valeur && valeur == 1;
    }

    private static ResultatDiagnostic? Maintenance() => !VautUn(CleMaintenance, NomMaintenance) ? null
        : new(Niveau.Attention, "Entretien automatique de Windows coupé",
            "Windows ne fait plus son entretien (nettoyage, optimisation des disques, vérifications). Le PC ralentit avec le temps.", "Corriger")
        {
            Confirmation = "Réactiver l'entretien automatique de Windows ?\n\nCe que ça change : Windows s'entretient de nouveau tout seul, quand tu n'utilises pas le PC.",
            Corriger = () =>
            {
                Historique.SupprimerValeurRegistre(Module, "Entretien automatique de Windows réactivé",
                    RegistryHive.LocalMachine, CleMaintenance, NomMaintenance);
                return Task.FromResult("L'entretien automatique est réactivé.");
            }
        };

    private static ResultatDiagnostic? Trim() => !VautUn(CleFichiers, NomTrim) ? null
        : new(Niveau.Attention, "Entretien du SSD désactivé (TRIM)",
            "Sans TRIM, un SSD ralentit et s'use plus vite.", "Corriger")
        {
            Confirmation = "Réactiver le TRIM ?\n\nCe que ça change : le SSD garde sa vitesse dans le temps. Tes fichiers ne sont pas touchés. Effectif après un redémarrage.",
            Corriger = () =>
            {
                Historique.ModifierValeurRegistre(Module, "Entretien du SSD (TRIM) réactivé",
                    RegistryHive.LocalMachine, CleFichiers, NomTrim, 0, RegistryValueKind.DWord);
                return Task.FromResult("Le TRIM est réactivé. Redémarre le PC pour terminer.");
            }
        };

    // ---------- Mode d'alimentation ----------

    private static async Task<ResultatDiagnostic?> AlimentationAsync()
    {
        // Sur un portable, le mode économie peut être un choix : on n'en parle que sur un PC fixe.
        if (SanteMateriel.BatteriePresente()) return null;
        if (LireMode(await SortieAsync("powercfg.exe", "/getactivescheme")) != Guid.Parse(ModeEconomie)) return null;
        return new(Niveau.Attention, "PC fixe bridé en mode économie d'énergie",
            "Le processeur ne donne pas toute sa vitesse alors que le PC est branché en permanence.", "Corriger")
        {
            Confirmation = "Passer en mode d'alimentation « Utilisation normale » ?\n\nCe que ça change : le processeur accélère quand il le faut et ralentit au repos.",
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
