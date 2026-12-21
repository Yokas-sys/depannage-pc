using System.IO;
using System.Management;
using Microsoft.Win32;
using LibreHardwareMonitor.Hardware;

namespace DepannagePC.Services;

public enum Niveau { Ok, Attention, Probleme }

public sealed record ResultatDiagnostic(Niveau Niveau, string Titre, string Detail, string? Action = null, string? Page = null)
{
    public string Pastille => Niveau switch { Niveau.Ok => "#22C55E", Niveau.Attention => "#F59E0B", _ => "#EF4444" };
    /// <summary>Page officielle à ouvrir dans le navigateur (adresse fixée par l'appli).</summary>
    public string? Lien { get; init; }
    /// <summary>Correction proposée, annulable depuis l'Historique. Renvoie le message à afficher.</summary>
    public Func<Task<string>>? Corriger { get; init; }
    /// <summary>Question posée avant de corriger.</summary>
    public string? Confirmation { get; init; }
    public string Etiquette => Niveau switch { Niveau.Ok => "Bon", Niveau.Attention => "À surveiller", _ => "À corriger" };
}

/// <summary>
/// Diagnostic en lecture seule : ne modifie rien, annonce l'état du PC en langage clair
/// et propose l'écran, le lien ou la correction annulable qui permet d'agir.
/// </summary>
public static class Diagnostic
{
    public static async Task<List<ResultatDiagnostic>> LancerAsync(IProgress<string>? progression = null)
    {
        var verifications = new (string Nom, Func<Task<List<ResultatDiagnostic>>> Lancer)[]
        {
            ("espace disque", Un(EspaceDisque)),
            ("santé des disques", Plusieurs(SanteMateriel.DiagnostiquerDisques)),
            ("batterie", Plusieurs(SanteMateriel.DiagnostiquerBatterie)),
            ("antivirus", Un(Antivirus)),
            ("mises à jour", Un(RedemarrageEnAttente)),
            ("durée d'allumage", Un(DureeAllumage)),
            ("programmes au démarrage", Un(ProgrammesDemarrage)),
            ("fichiers temporaires", Un(FichiersTemporaires)),
            ("points de restauration", Un(PointsRestauration)),
            ("températures", Un(Temperatures)),
            ("mémoire", Un(Memoire)),
            ("pilotes", Plusieurs(Pilotes.Diagnostiquer)),
            ("plantages récents", Plusieurs(Plantages.Diagnostiquer)),
            ("réglages de Windows", ReglagesSuspects.DiagnostiquerAsync),
            // En dernier : la mesure serait faussée par les autres vérifications.
            ("activité au repos", ActiviteRepos.DiagnostiquerAsync),
        };
        var resultats = new List<ResultatDiagnostic>();
        for (var i = 0; i < verifications.Length; i++)
        {
            var (nom, lancer) = verifications[i];
            progression?.Report($"Analyse en cours ({i + 1}/{verifications.Length}) : {nom}...");
            try { resultats.AddRange(await Task.Run(lancer)); }
            catch (Exception ex) { Journal.Ecrire($"Diagnostic, {nom} : {ex.Message}"); }
        }
        Journal.Ecrire("Diagnostic : " + string.Join(" | ", resultats.Select(r => $"{r.Etiquette} - {r.Titre}")));
        return resultats.OrderByDescending(r => r.Niveau).ToList();
    }

    private static Func<Task<List<ResultatDiagnostic>>> Un(Func<ResultatDiagnostic?> f) =>
        () => Task.FromResult(f() is { } r ? new List<ResultatDiagnostic> { r } : new());

    private static Func<Task<List<ResultatDiagnostic>>> Plusieurs(Func<List<ResultatDiagnostic>> f) =>
        () => Task.FromResult(f());

    private static ResultatDiagnostic EspaceDisque()
    {
        var systeme = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        var libreGo = systeme.AvailableFreeSpace / 1e9;
        var pourcent = 100.0 * systeme.AvailableFreeSpace / systeme.TotalSize;
        var detail = $"{libreGo:0.0} Go libres sur {systeme.TotalSize / 1e9:0} Go ({pourcent:0} %).";
        if (pourcent < 10 || libreGo < 10)
            return new(Niveau.Probleme, "Disque système presque plein", detail + " Windows ralentit et les mises à jour peuvent échouer.");
        if (pourcent < 20)
            return new(Niveau.Attention, "Espace disque limité", detail);
        return new(Niveau.Ok, "Espace disque suffisant", detail);
    }

    private static ResultatDiagnostic Antivirus()
    {
        using var recherche = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
        var produits = recherche.Get().Cast<ManagementObject>().Select(p => (
            Nom: p["displayName"]?.ToString() ?? "?",
            Etat: Convert.ToInt32(p["productState"] ?? 0))).ToList();
        // productState : le 2e octet vaut 0x10 (ou 0x11) quand la protection en temps réel est active.
        var actifs = produits.Where(p => ((p.Etat >> 8) & 0x10) != 0).ToList();
        if (actifs.Count == 0)
            return new(Niveau.Probleme, "Aucun antivirus actif",
                produits.Count == 0 ? "Aucun antivirus détecté." : "Antivirus présent mais désactivé : " + string.Join(", ", produits.Select(p => p.Nom)) + ".");
        return new(Niveau.Ok, "Protection antivirus active", string.Join(", ", actifs.Select(p => p.Nom)));
    }

    private static ResultatDiagnostic? RedemarrageEnAttente()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        var enAttente =
            hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") is not null ||
            hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") is not null;
        return enAttente
            ? new(Niveau.Attention, "Redémarrage en attente", "Windows a installé des mises à jour qui demandent un redémarrage. Redémarre avant toute réparation.")
            : null;
    }

    private static ResultatDiagnostic DureeAllumage()
    {
        var duree = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var texte = duree.TotalDays >= 1 ? $"{duree.TotalDays:0} jour(s)" : $"{duree.TotalHours:0} heure(s)";
        return duree.TotalDays > 7
            ? new(Niveau.Attention, "Pas de vrai redémarrage depuis longtemps",
                $"Windows tourne sans interruption depuis {texte}. Avec le démarrage rapide, « Arrêter » ne remet pas Windows à zéro : utilise « Redémarrer » de temps en temps pour libérer la mémoire et terminer les mises à jour.")
            : new(Niveau.Ok, "Redémarré récemment", $"Allumé depuis {texte}.");
    }

    private static ResultatDiagnostic ProgrammesDemarrage()
    {
        var liste = Demarrage.Lister();
        var actifs = liste.Count(e => e.Active);
        var recommandes = liste.Where(e => e.Active && e.Classement == Classement.Recommande).Select(e => e.Nom).ToList();
        if (recommandes.Count >= 3)
            return new(Niveau.Attention, $"{recommandes.Count} programmes inutiles au démarrage",
                $"{string.Join(", ", recommandes)} ralentissent l'allumage et peuvent être désactivés sans souci.", "Voir", "startup");
        return new(Niveau.Ok, "Démarrage propre", $"{actifs} programme(s) lancés au démarrage" +
            (recommandes.Count > 0 ? $", dont {recommandes.Count} facultatif(s)." : "."), recommandes.Count > 0 ? "Voir" : null, "startup");
    }

    private static ResultatDiagnostic FichiersTemporaires()
    {
        long total = 0;
        foreach (var dossier in new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") })
            total += Taille(dossier);
        var go = total / 1e9;
        return go > 2
            ? new(Niveau.Attention, "Beaucoup de fichiers temporaires", $"{go:0.0} Go récupérables sans risque.")
            : new(Niveau.Ok, "Fichiers temporaires", $"{total / 1e6:0} Mo, rien d'urgent.");
    }

    private static long Taille(string dossier)
    {
        long total = 0;
        if (!Directory.Exists(dossier)) return 0;
        var options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            foreach (var f in new DirectoryInfo(dossier).EnumerateFiles("*", options))
            {
                try { total += f.Length; } catch { }
            }
        }
        catch { }
        return total;
    }

    private static ResultatDiagnostic PointsRestauration()
    {
        using var recherche = new ManagementObjectSearcher(@"root\default", "SELECT CreationTime FROM SystemRestore");
        var dates = recherche.Get().Cast<ManagementObject>()
            .Select(p => ManagementDateTimeConverter.ToDateTime(p["CreationTime"].ToString()!)).ToList();
        if (dates.Count == 0)
            return new(Niveau.Attention, "Aucun point de restauration",
                "En cas de pépin, Windows n'a pas d'état antérieur où revenir. DépannagePC en crée un avant chaque action risquée ; vérifie que la protection du système est activée sur C:.");
        var dernier = dates.Max();
        return new(Niveau.Ok, "Point de restauration disponible", $"Dernier : {dernier:dd/MM/yyyy HH:mm} ({dates.Count} au total).");
    }

    private static ResultatDiagnostic? Temperatures()
    {
        var mesures = Capteurs.Partage.Lire();
        var cpu = mesures.Where(m => m.Type == SensorType.Temperature && m.Valeur is > 0 and < 125 &&
                                     (m.Nom.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                                      m.Nom.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                                      m.Nom.Contains("Core (Tctl/Tdie)", StringComparison.OrdinalIgnoreCase)))
            .Select(m => m.Valeur!.Value).DefaultIfEmpty(float.NaN).Max();
        if (float.IsNaN(cpu))
            return Capteurs.PawnIoInstalle ? null
                : new(Niveau.Attention, "Température du processeur illisible", "Il manque un petit pilote gratuit (PawnIO). Il s'installe en un clic depuis l'écran Températures.", "Installer", "dashboard");
        if (cpu >= 90)
            return new(Niveau.Probleme, "Processeur très chaud", $"{cpu:0} °C : si le PC ne fait rien de lourd en ce moment, vérifie la poussière, la pâte thermique et le ventilateur.", "Voir", "dashboard");
        if (cpu >= 75)
            return new(Niveau.Attention, "Processeur chaud", $"{cpu:0} °C : surveille la ventilation.", "Voir", "dashboard");
        return new(Niveau.Ok, "Température normale", $"Processeur à {cpu:0} °C.", "Voir", "dashboard");
    }

    private static ResultatDiagnostic Memoire()
    {
        using var recherche = new ManagementObjectSearcher("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem");
        var os = recherche.Get().Cast<ManagementObject>().First();
        var totalGo = Convert.ToDouble(os["TotalVisibleMemorySize"]) / 1024 / 1024;
        // Mémoire réellement installée : la carte graphique intégrée en réserve une partie, ce qui
        // ferait passer un PC de 8 Go pour un PC de 7 Go.
        var installeGo = GetPhysicallyInstalledSystemMemory(out var ko) ? ko / 1024.0 / 1024 : totalGo;
        var libreGo = Convert.ToDouble(os["FreePhysicalMemory"]) / 1024 / 1024;
        var utilise = 100 * (1 - libreGo / totalGo);
        var detail = $"{installeGo:0} Go installés, {utilise:0} % utilisés.";
        if (installeGo < 7.5)
            return new(Niveau.Attention, "Peu de mémoire vive", detail + " Avec moins de 8 Go, Windows 11 est souvent lent.");
        return utilise > 90
            ? new(Niveau.Attention, "Mémoire presque pleine", detail + " Ferme des programmes ou redémarre.")
            : new(Niveau.Ok, "Mémoire vive suffisante", detail);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool GetPhysicallyInstalledSystemMemory(out long totalKo);
}
