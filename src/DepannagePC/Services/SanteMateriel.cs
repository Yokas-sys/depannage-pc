using System.Globalization;
using System.IO;
using System.Management;
using System.Xml.Linq;

namespace DepannagePC.Services;

/// <summary>Usure : pourcentage de vie consommée (SSD). Null quand le disque ne fournit pas l'information.</summary>
public sealed record EtatDisque(string Nom, int Sante, int? Usure = null, long? Heures = null, ulong? ErreursNonCorrigees = null);

public sealed record EtatBatterie(long CapaciteOrigine, long CapaciteActuelle, int Cycles);

/// <summary>Santé détaillée des disques et de la batterie, en lecture seule.</summary>
public static class SanteMateriel
{
    // ---------- Disques ----------

    public static List<ResultatDiagnostic> DiagnostiquerDisques()
    {
        using var recherche = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk");
        using var trouves = recherche.Get();
        var disques = new List<EtatDisque>();
        foreach (var d in trouves.Cast<ManagementObject>())
            using (d)
            {
                var etat = new EtatDisque(d["FriendlyName"]?.ToString()?.Trim() ?? "Disque", Convert.ToInt32(d["HealthStatus"] ?? 0));
                try
                {
                    using var compteurs = d.GetRelated("MSFT_StorageReliabilityCounter");
                    foreach (var c in compteurs.Cast<ManagementObject>())
                        using (c)
                            etat = etat with
                            {
                                Usure = c["Wear"] is { } u ? Convert.ToInt32(u) : null,
                                Heures = c["PowerOnHours"] is { } h ? Convert.ToInt64(h) : null,
                                ErreursNonCorrigees = c["ReadErrorsUncorrected"] is { } e ? Convert.ToUInt64(e) : null,
                            };
                }
                catch (Exception ex) { Journal.Ecrire($"Compteurs du disque {etat.Nom} : {ex.Message}"); }
                disques.Add(etat);
            }
        return disques.Select(EvaluerDisque).ToList();
    }

    internal static ResultatDiagnostic EvaluerDisque(EtatDisque d)
    {
        var infos = new List<string>();
        // 0 % est ambigu : SSD neuf, ou disque qui ne mesure pas son usure. On ne l'affiche pas.
        if (d.Usure is > 0 and <= 255) infos.Add($"usure {d.Usure} %");
        if (d.Heures is > 0) infos.Add($"{d.Heures.Value.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} heures de fonctionnement");
        if (d.ErreursNonCorrigees is > 0) infos.Add($"{d.ErreursNonCorrigees} erreur(s) de lecture non corrigée(s)");
        var detail = d.Nom + (infos.Count > 0 ? " : " + string.Join(", ", infos) : "") + ".";

        // Santé Windows : 0 = sain, 1 = avertissement, 2 = défaillant, 5 = inconnu (USB, disques virtuels).
        if (d.Sante == 2)
            return new(Niveau.Probleme, "Un disque est en mauvaise santé", detail + " Sauvegardez vos données dès maintenant et prévoyez son remplacement.") { Technicien = "Un disque est défaillant : son contenu peut être perdu." };
        if (d.Usure is >= 95 and <= 255)
            return new(Niveau.Probleme, "Un SSD arrive en fin de vie", detail + " Sauvegardez vos données et prévoyez son remplacement.") { Technicien = "Un SSD arrive en fin de vie : son contenu peut être perdu." };
        if (d.Sante == 1 || d.ErreursNonCorrigees is > 0)
            return new(Niveau.Attention, "Un disque montre des signes de faiblesse", detail + " Sauvegardez vos données.") { Technicien = "Un disque montre des signes de faiblesse." };
        if (d.Usure is >= 80 and < 95)
            return new(Niveau.Attention, "Un SSD présente une usure importante", detail + " Il fonctionne encore : conservez une sauvegarde et prévoyez son remplacement.");
        return d.Sante == 0
            ? new(Niveau.Ok, "Disque en bonne santé", detail)
            : new(Niveau.Info, "Santé du disque inconnue", detail + " Il ne donne pas cette information : c'est courant sur les clés et disques USB.");
    }

    // ---------- Batterie ----------

    public static List<ResultatDiagnostic> DiagnostiquerBatterie()
    {
        if (!BatteriePresente()) return new();
        // Rapport officiel de Windows, le seul qui donne la capacité d'origine sur tous les portables.
        Historique.Preparer();
        var fichier = Path.Combine(Historique.Dossier, $"batterie.{Guid.NewGuid():N}.xml");
        try
        {
            var code = ExecuteurCommande.ExecuterAsync(Path.Combine(Environment.SystemDirectory, "powercfg.exe"),
                $"/batteryreport /xml /output \"{fichier}\"", ExecuteurCommande.EncodageOem, _ => { }, CancellationToken.None)
                .GetAwaiter().GetResult();
            if (code != 0 || !File.Exists(fichier)) throw new InvalidOperationException($"rapport de batterie refusé par Windows (code {code}).");
            return LireRapport(XDocument.Load(fichier)).Select(EvaluerBatterie).ToList();
        }
        finally { try { File.Delete(fichier); } catch { } }
    }

    internal static bool BatteriePresente()
    {
        using var recherche = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_Battery");
        using var trouvees = recherche.Get();
        return trouvees.Count > 0;
    }

    internal static List<EtatBatterie> LireRapport(XDocument rapport)
    {
        static long Nombre(XElement b, string nom) =>
            long.TryParse(b.Elements().FirstOrDefault(e => e.Name.LocalName == nom)?.Value, out var v) ? v : 0;
        return rapport.Descendants().Where(e => e.Name.LocalName == "Battery")
            .Select(b => new EtatBatterie(Nombre(b, "DesignCapacity"), Nombre(b, "FullChargeCapacity"), (int)Nombre(b, "CycleCount")))
            .Where(b => b.CapaciteOrigine > 0 && b.CapaciteActuelle > 0).ToList();
    }

    internal static ResultatDiagnostic EvaluerBatterie(EtatBatterie b)
    {
        var reste = Math.Min(100, 100.0 * b.CapaciteActuelle / b.CapaciteOrigine);
        var detail = $"Elle conserve {reste:0} % de sa capacité d'origine" + (b.Cycles > 0 ? $", après {b.Cycles} cycles de charge." : ".");
        if (reste < 40)
            return new(Niveau.Probleme, "Batterie en fin de vie", detail + " Son remplacement est conseillé.");
        if (reste < 60)
            return new(Niveau.Attention, "Batterie usée", detail + " L'autonomie a nettement baissé : prévoyez un remplacement si nécessaire.");
        return new(Niveau.Ok, "Batterie en bon état", detail);
    }
}
