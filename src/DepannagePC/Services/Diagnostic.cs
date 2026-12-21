using System.IO;
using System.Management;
using Microsoft.Win32;
using LibreHardwareMonitor.Hardware;

namespace DepannagePC.Services;

/// <summary>Info : ni bon ni mauvais, par exemple une vérification impossible sur ce PC.</summary>
public enum Niveau { Ok, Info, Attention, Probleme }

public sealed record ResultatDiagnostic(Niveau Niveau, string Titre, string Detail, string? Action = null, string? Page = null)
{
    public string Pastille => Niveau switch { Niveau.Ok => "#22C55E", Niveau.Info => "#9CA3AF", Niveau.Attention => "#F59E0B", _ => "#EF4444" };
    /// <summary>Page web officielle ou page de Windows à ouvrir (adresse fixée par l'appli).</summary>
    public string? Lien { get; init; }
    /// <summary>Correction proposée, annulable depuis l'Historique. Renvoie le message à afficher.</summary>
    public Func<Task<string>>? Corriger { get; init; }
    /// <summary>Question posée avant de corriger.</summary>
    public string? Confirmation { get; init; }
    public string Etiquette => Niveau switch { Niveau.Ok => "Bon", Niveau.Info => "Non vérifié", Niveau.Attention => "À surveiller", _ => "À corriger" };
}

/// <summary>
/// Diagnostic en lecture seule : ne modifie rien, annonce l'état du PC en langage clair
/// et propose l'écran, le lien ou la correction annulable qui permet d'agir.
/// </summary>
public static class Diagnostic
{
    public static async Task<List<ResultatDiagnostic>> LancerAsync(IProgress<string>? progression = null)
    {
        var rapides = new (string Nom, Func<Task<List<ResultatDiagnostic>>> Lancer)[]
        {
            ("version et mises à jour de Windows", Plusieurs(WindowsAJour.Diagnostiquer)),
            ("espace disque", Un(EspaceDisque)),
            ("autres disques", Plusieurs(AutresDisques)),
            ("santé des disques", Plusieurs(SanteMateriel.DiagnostiquerDisques)),
            ("batterie", Plusieurs(SanteMateriel.DiagnostiquerBatterie)),
            ("antivirus", Un(Antivirus)),
            ("pare-feu", Un(PareFeu.Diagnostiquer)),
            ("redémarrage en attente", Un(RedemarrageEnAttente)),
            ("durée d'allumage", Un(DureeAllumage)),
            ("programmes au démarrage", Un(ProgrammesDemarrage)),
            ("fichiers temporaires", Un(FichiersTemporaires)),
            ("points de restauration", Un(PointsRestauration)),
            ("mémoire", Un(Memoire)),
            ("pilotes", Plusieurs(Pilotes.Diagnostiquer)),
            ("plantages récents", Plusieurs(Plantages.Diagnostiquer)),
            ("horloge de Windows", Un(ReglagesSuspects.HorlogeAsync)),
            ("entretien de Windows", Un(ReglagesSuspects.Maintenance)),
            ("entretien du SSD", Un(ReglagesSuspects.Trim)),
            ("mode d'alimentation", Un(ReglagesSuspects.AlimentationAsync)),
        };
        // En dernier et une par une : ces mesures seraient faussées par les autres vérifications.
        var mesures = new (string Nom, Func<Task<List<ResultatDiagnostic>>> Lancer)[]
        {
            ("activité au repos", ActiviteRepos.DiagnostiquerAsync),
            ("température du processeur", Un(TemperatureAsync)),
        };
        var total = rapides.Length + mesures.Length;
        var faites = 0;
        progression?.Report("Analyse en cours...");

        async Task<(string Nom, List<ResultatDiagnostic>? Resultats)> VerifierAsync(string nom, Func<Task<List<ResultatDiagnostic>>> lancer)
        {
            var r = await ExecuterAsync(nom, lancer, DelaiMaximal);
            progression?.Report($"Analyse en cours ({Interlocked.Increment(ref faites)}/{total}) : {nom}, terminé");
            return (nom, r);
        }

        // Quatre à la fois : ces vérifications attendent surtout Windows, sans surcharger un petit PC.
        using var places = new SemaphoreSlim(4);
        var lots = (await Task.WhenAll(rapides.Select(async v =>
        {
            await places.WaitAsync();
            try { return await VerifierAsync(v.Nom, v.Lancer); }
            finally { places.Release(); }
        }))).ToList();
        foreach (var (nom, lancer) in mesures) lots.Add(await VerifierAsync(nom, lancer));

        // L'ordre d'affichage reste celui de la liste, quelle que soit la vérification finie en premier.
        var resultats = lots.SelectMany(l => l.Resultats ?? new()).ToList();
        var echecs = lots.Where(l => l.Resultats is null).Select(l => l.Nom).ToList();
        // Ne jamais laisser croire que tout va bien quand une vérification n'a pas pu se faire.
        if (echecs.Count > 0)
            resultats.Add(new(Niveau.Info, "Certaines vérifications n'ont pas pu se faire",
                $"Windows n'a pas donné l'information pour : {string.Join(", ", echecs)}. Ce n'est pas forcément une panne ; le détail est dans le journal.", "Voir", "log"));
        Journal.Ecrire("Diagnostic : " + string.Join(" | ", resultats.Select(r => $"{r.Etiquette} - {r.Titre}")));
        return resultats.OrderByDescending(r => r.Niveau).ToList();
    }

    /// <summary>Un service de Windows abîmé peut ne jamais répondre : le diagnostic continue sans lui.</summary>
    private static readonly TimeSpan DelaiMaximal = TimeSpan.FromSeconds(60);

    /// <summary>Résultats de la vérification, ou null si elle a échoué ou n'a pas répondu à temps.</summary>
    internal static async Task<List<ResultatDiagnostic>?> ExecuterAsync(string nom, Func<Task<List<ResultatDiagnostic>>> lancer, TimeSpan delai)
    {
        try { return await Task.Run(lancer).WaitAsync(delai); }
        catch (TimeoutException) { Journal.Ecrire($"Diagnostic, {nom} : pas de réponse après {delai.TotalSeconds:0} secondes."); }
        catch (Exception ex) { Journal.Ecrire($"Diagnostic, {nom} : {ex.Message}"); }
        return null;
    }

    private static Func<Task<List<ResultatDiagnostic>>> Un(Func<ResultatDiagnostic?> f) =>
        () => Task.FromResult(f() is { } r ? new List<ResultatDiagnostic> { r } : new());

    private static Func<Task<List<ResultatDiagnostic>>> Un(Func<Task<ResultatDiagnostic?>> f) =>
        async () => await f() is { } r ? new List<ResultatDiagnostic> { r } : new();

    private static Func<Task<List<ResultatDiagnostic>>> Plusieurs(Func<List<ResultatDiagnostic>> f) =>
        () => Task.FromResult(f());

    private static ResultatDiagnostic EspaceDisque()
    {
        var systeme = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        return EvaluerEspace(systeme.AvailableFreeSpace, systeme.TotalSize);
    }

    /// <summary>Le pourcentage seul trompe : 15 % d'un disque de 2 To laisse 300 Go, largement assez.</summary>
    internal static ResultatDiagnostic EvaluerEspace(long libre, long taille)
    {
        var libreGo = libre / 1e9;
        var pourcent = 100.0 * libre / taille;
        var detail = $"{libreGo:0.0} Go libres sur {taille / 1e9:0} Go ({pourcent:0} %).";
        if (libreGo < 10 || (pourcent < 10 && libreGo < 25))
            return new(Niveau.Probleme, "Disque système presque plein",
                detail + " Windows ralentit et les mises à jour peuvent échouer. Libère de la place.", "Faire de la place") { Lien = PageStockage };
        if (libreGo < 30 || (pourcent < 15 && libreGo < 60))
            return new(Niveau.Attention, "Espace disque limité", detail + " Pense à faire un peu de tri.", "Faire de la place") { Lien = PageStockage };
        return new(Niveau.Ok, "Espace disque suffisant", detail);
    }

    private static List<ResultatDiagnostic> AutresDisques()
    {
        var systeme = Path.GetPathRoot(Environment.SystemDirectory);
        return DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady && !d.Name.Equals(systeme, StringComparison.OrdinalIgnoreCase))
            .Select(d => EvaluerAutreDisque(d.Name.TrimEnd('\\'), d.VolumeLabel, d.TotalFreeSpace, d.TotalSize))
            .OfType<ResultatDiagnostic>().ToList();
    }

    /// <summary>Un disque de données plein ne ralentit pas Windows : simple rappel, et rien si tout va bien.</summary>
    internal static ResultatDiagnostic? EvaluerAutreDisque(string lettre, string nom, long libre, long taille)
    {
        // Petites partitions de récupération ou du constructeur : pleines par nature.
        if (taille < 32e9 || libre > 20e9 || 100.0 * libre / taille >= 5) return null;
        return new(Niveau.Attention, $"Disque {lettre} presque plein",
            $"{(nom.Length > 0 ? nom + " : " : "")}{libre / 1e9:0.0} Go libres sur {taille / 1e9:0} Go. Tu ne pourras bientôt plus rien y enregistrer.", "Faire de la place") { Lien = PageStockage };
    }

    /// <summary>Page « Stockage » des Paramètres de Windows, qui propose le nettoyage officiel.</summary>
    private const string PageStockage = "ms-settings:storagesense";

    private static ResultatDiagnostic Antivirus()
    {
        using var recherche = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
        return EvaluerAntivirus(recherche.Get().Cast<ManagementObject>().Select(p => (
            p["displayName"]?.ToString() ?? "?", Convert.ToInt32(p["productState"] ?? 0))).ToList());
    }

    /// <summary>
    /// productState : 0xF000 = état (0x1000 actif, 0x2000 en pause, 0x3000 licence expirée, 0 arrêté) ;
    /// 0x00F0 = signatures (0 à jour).
    /// </summary>
    internal static ResultatDiagnostic EvaluerAntivirus(IReadOnlyList<(string Nom, int Etat)> produits)
    {
        var actifs = produits.Where(p => (p.Etat & 0xF000) == 0x1000).ToList();
        if (actifs.Count == 0)
            return new(Niveau.Probleme, "Aucun antivirus actif",
                (produits.Count == 0 ? "Aucun antivirus détecté." : "Antivirus arrêté, en pause ou expiré : " + string.Join(", ", produits.Select(p => p.Nom)) + ".") +
                " Ouvre la Sécurité Windows pour le réactiver. Si un antivirus payant a expiré, désinstalle-le : celui de Windows, gratuit, prend le relais.",
                "Ouvrir") { Lien = "windowsdefender:" };
        var noms = string.Join(", ", actifs.Select(p => p.Nom));
        if (actifs.All(p => (p.Etat & 0x00F0) != 0))
            return new(Niveau.Attention, "Antivirus pas à jour", noms + " : lance sa mise à jour, sinon il ne reconnaît pas les menaces récentes.", "Ouvrir") { Lien = "windowsdefender:" };
        return new(Niveau.Ok, "Protection antivirus active", noms);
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
        var texte = duree.TotalDays >= 1 ? $"{duree.TotalDays:0} jour(s)" : duree.TotalHours >= 1 ? $"{duree.TotalHours:0} heure(s)" : "moins d'une heure";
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
        // Le compte de la session, même si l'appli tourne avec un autre compte administrateur.
        var temporaires = Utilisateur.DossierProfil is { } profil ? Path.Combine(profil, @"AppData\Local\Temp") : Path.GetTempPath();
        foreach (var dossier in new[] { temporaires, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") })
            total += Taille(dossier);
        var go = total / 1e9;
        return go > 2
            ? new(Niveau.Attention, "Beaucoup de fichiers temporaires", $"{go:0.0} Go. Windows peut en supprimer une bonne partie, dans « Fichiers temporaires ».", "Nettoyer") { Lien = PageStockage }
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
                "En cas de pépin, Windows n'a pas d'état antérieur où revenir. Dans la fenêtre qui s'ouvre, choisis C:, puis Configurer, et active la protection du système.", "Activer")
                { Lien = Path.Combine(Environment.SystemDirectory, "SystemPropertiesProtection.exe") };
        var dernier = dates.Max();
        return new(Niveau.Ok, "Point de restauration disponible", $"Dernier : {dernier:dd/MM/yyyy HH:mm} ({dates.Count} au total).");
    }

    private static async Task<ResultatDiagnostic?> TemperatureAsync()
    {
        // Un processeur monte de 20 °C en une fraction de seconde : une seule lecture ne prouve rien.
        var lectures = new List<float>();
        for (var i = 0; i < 5; i++)
        {
            if (i > 0) await Task.Delay(600);
            var cpu = Capteurs.Partage.Lire()
                .Where(m => m.Type == SensorType.Temperature && m.Valeur is > 0 and < 125 &&
                            !m.Nom.StartsWith("GPU", StringComparison.OrdinalIgnoreCase) &&
                            (m.Nom.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                             m.Nom.Contains("Tctl", StringComparison.OrdinalIgnoreCase)))
                .Select(m => m.Valeur!.Value).DefaultIfEmpty(float.NaN).Max();
            if (!float.IsNaN(cpu)) lectures.Add(cpu);
        }
        if (lectures.Count > 0) return EvaluerTemperature(lectures);
        if (Capteurs.PawnIoInstalle) throw new InvalidOperationException("aucun capteur de température du processeur reconnu.");
        return new(Niveau.Info, "Température du processeur illisible", "Il manque un petit pilote gratuit (PawnIO). Il s'installe en un clic depuis l'écran Températures.", "Installer", "dashboard");
    }

    internal static ResultatDiagnostic EvaluerTemperature(IReadOnlyCollection<float> lectures)
    {
        var cpu = lectures.Order().ElementAt(lectures.Count / 2);
        if (cpu >= 90)
            return new(Niveau.Probleme, "Processeur très chaud", $"{cpu:0} °C sans gros travail en cours. Dépoussière le PC et vérifie que le ventilateur tourne ; sinon la pâte thermique est à refaire.", "Voir", "dashboard");
        if (cpu >= 75)
            return new(Niveau.Attention, "Processeur chaud au repos", $"{cpu:0} °C. Vérifie que les aérations ne sont pas bouchées. Si un programme lourd est ouvert, ferme-le et relance le diagnostic.", "Voir", "dashboard");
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
