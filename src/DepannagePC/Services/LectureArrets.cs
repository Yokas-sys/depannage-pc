using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Xml.Linq;

namespace DepannagePC.Services;

/// <summary>
/// Rassemble les traces des arrêts anormaux : journaux de Windows, fichiers de plantage et rapports d'incident. Lecture seule.
/// Un journal ou un fichier illisible est noté dans le journal de l'application, sans interrompre le reste.
/// </summary>
public static class LectureArrets
{
    /// <summary>Événement 41, tel que Windows l'écrit au redémarrage suivant.</summary>
    internal sealed record Redemarrage(DateTime Date, uint Code, bool Bouton, bool Veille, DateTime? Coupure);

    /// <summary>Un signalement isolé de la carte graphique ; plusieurs peuvent décrire le même incident.</summary>
    internal sealed record Signalement(DateTime Date, uint? Code, string Source, int Id, string Message, VidagePlantage? Vidage = null);

    private const int MaximumEvenements = 12;
    private static readonly TimeSpan Avant = TimeSpan.FromMinutes(10), Apres = TimeSpan.FromMinutes(3);
    private static readonly string[] SourcesAffichage = ["Display", "nvlddmkm", "amdkmdag", "amdwddmg", "amduw23g", "atikmdag", "igfx", "igfxn", "igfxnd"];

    /// <param name="details">Faux pour le diagnostic, qui n'a besoin que du nombre et de la cause des arrêts.</param>
    public static List<Arret> Lire(bool details = true)
    {
        var redemarrages = Essayer("arrêts brutaux", LireRedemarrages);
        var bleus = Essayer("écrans bleus", LireEcransBleus);
        var vidages = Essayer("fichiers de plantage", LireVidages);
        var affichage = Essayer("incidents d'affichage", LireAffichage);
        var decrire = details ? DecrireAvecMemoire() : null;
        var arrets = Rapprocher(redemarrages, bleus, vidages, decrire);
        if (details) arrets = arrets.Select(a => a with { Evenements = Essayer("événements proches", () => LireAutour(a)) }).ToList();
        (arrets, var isoles) = Rattacher(affichage, arrets);
        return arrets.Concat(Regrouper(isoles, decrire)).OrderByDescending(a => a.Moment).ToList();
    }

    private static List<T> Essayer<T>(string quoi, Func<List<T>> lire)
    {
        try { return lire(); }
        catch (Exception ex) when (ex is EventLogException or IOException or UnauthorizedAccessException)
        {
            Journal.Ecrire($"Arrêts, {quoi} : {ex.Message}");
            return [];
        }
    }

    private static Func<PiloteCharge, PiloteFichier> DecrireAvecMemoire()
    {
        var connus = new Dictionary<string, PiloteFichier>(StringComparer.OrdinalIgnoreCase);
        return p => connus.TryGetValue(p.Chemin, out var f) ? f : connus[p.Chemin] = PiloteFichier.Decrire(p);
    }

    // ---------- Rapprochement (sans accès à Windows, donc testable) ----------

    /// <summary>Un même plantage laisse jusqu'à trois traces : l'événement 41, le rapport d'écran bleu et un fichier. Elles sont réunies ici.</summary>
    internal static List<Arret> Rapprocher(IEnumerable<Redemarrage> redemarrages, IEnumerable<(DateTime Date, uint Code)> bleus, IEnumerable<VidagePlantage> vidages, Func<PiloteCharge, PiloteFichier>? decrire)
    {
        var restants = vidages.OrderByDescending(v => v.Date).ToList();
        var rapports = bleus.OrderByDescending(b => b.Date).ToList();
        var arrets = new List<Arret>();
        // Du plus ancien au plus récent : un fichier appartient au premier redémarrage qui le suit.
        foreach (var r in redemarrages.OrderBy(r => r.Date))
        {
            var rapport = rapports.FindIndex(b => (b.Date - r.Date).Duration() < TimeSpan.FromMinutes(15));
            var code = r.Code != 0 ? r.Code : rapport >= 0 ? rapports[rapport].Code : 0;
            if (rapport >= 0) rapports.RemoveAt(rapport);
            var debut = (r.Coupure ?? r.Date.AddDays(-1)).AddMinutes(-15);
            var vidage = restants.Find(v => v.Date >= debut && v.Date <= r.Date.AddMinutes(1) && (code == 0 || CodesPlantage.Normaliser(v.Code) == CodesPlantage.Normaliser(code)));
            if (vidage is not null) restants.RemoveAll(v => v.Date == vidage.Date);   // Minidump et MEMORY.DMP décrivent le même plantage
            if (code == 0 && vidage is not null) code = vidage.Code;
            arrets.Add(Completer(new()
            {
                Cause = Arrets.Classer(code, r.Bouton, r.Veille), Date = r.Date,
                Coupure = r.Coupure ?? vidage?.Date, Code = code == 0 ? null : code,
            }, vidage, decrire));
        }
        foreach (var (date, code) in rapports)
        {
            var vidage = restants.Find(v => v.Date <= date && v.Date > date.AddDays(-1) && CodesPlantage.Normaliser(v.Code) == CodesPlantage.Normaliser(code));
            if (vidage is not null) restants.RemoveAll(v => v.Date == vidage.Date);
            arrets.Add(Completer(new() { Cause = CauseArret.EcranBleu, Date = date, Coupure = vidage?.Date, Code = code == 0 ? null : code }, vidage, decrire));
        }
        foreach (var v in restants.DistinctBy(v => v.Date))
            arrets.Add(Completer(new() { Cause = CauseArret.EcranBleu, Date = v.Date, Code = v.Code }, v, decrire));
        return arrets;
    }

    private static Arret Completer(Arret a, VidagePlantage? vidage, Func<PiloteCharge, PiloteFichier>? decrire)
    {
        if (vidage is null) return a;
        if (decrire is null) return a with { Vidage = vidage };
        var designe = vidage.Designe is { } d ? decrire(d) : null;
        return a with
        {
            Vidage = vidage,
            // Le noyau est « désigné » dans la plupart des plantages, car il exécute la demande d'un autre : cela n'apprend rien.
            Designe = "ntoskrnl.exe".Equals(designe?.Nom, StringComparison.OrdinalIgnoreCase) ? null : designe,
            Presents = vidage.EnCours.Select(decrire).Where(p => !p.DeWindows && p.Nom != designe?.Nom).DistinctBy(p => p.Nom).Take(5).ToList(),
        };
    }

    /// <summary>Un signalement de la carte graphique proche d'un arrêt en fait partie : il ne compte pas comme un second incident.</summary>
    internal static (List<Arret> Arrets, List<Signalement> Isoles) Rattacher(IReadOnlyCollection<Signalement> signalements, IEnumerable<Arret> arrets)
    {
        var isoles = signalements.ToList();
        var complets = arrets.Select(a =>
        {
            var proches = isoles.Where(s => s.Date >= a.Moment - Avant && s.Date <= a.Date + Apres).ToList();
            if (proches.Count == 0) return a;
            isoles.RemoveAll(proches.Contains);
            return a with { Evenements = Trier(a.Evenements.Concat(proches.Select(EnEvenement))) };
        }).ToList();
        return (complets, isoles);
    }

    /// <summary>Des signalements qui se suivent à moins de cinq minutes décrivent un seul incident.</summary>
    internal static List<Arret> Regrouper(IEnumerable<Signalement> signalements, Func<PiloteCharge, PiloteFichier>? decrire = null)
    {
        var groupes = new List<List<Signalement>>();
        foreach (var s in signalements.OrderBy(s => s.Date))
        {
            if (groupes.Count > 0 && s.Date - groupes[^1][^1].Date < TimeSpan.FromMinutes(5)) groupes[^1].Add(s);
            else groupes.Add([s]);
        }
        return groupes.Select(g => Completer(new Arret
        {
            Cause = CauseArret.Affichage, Date = g[0].Date, Repetitions = g.Count, Code = g.Select(s => s.Code).FirstOrDefault(c => c is not null),
            Evenements = Trier(g.Select(EnEvenement)),
        }, g.Select(s => s.Vidage).FirstOrDefault(v => v is not null), decrire)).ToList();
    }

    private static Evenement EnEvenement(Signalement s) => new(s.Date, s.Source, s.Id, s.Message, GenreEvenement.Affichage);

    /// <summary>Un message répété n'apparaît qu'une fois. Si la place manque, les plus parlants sont gardés ; l'ordre est celui du temps.</summary>
    private static List<Evenement> Trier(IEnumerable<Evenement> evenements) =>
        evenements.OrderBy(e => e.Date).DistinctBy(e => (e.Source, e.Id, e.Message))
            .OrderByDescending(e => e.Genre != GenreEvenement.Autre).ThenByDescending(e => e.Date).Take(MaximumEvenements).OrderBy(e => e.Date).ToList();

    // ---------- Journaux ----------

    private static List<Redemarrage> LireRedemarrages()
    {
        // L'événement 6008, écrit au même redémarrage, donne l'heure du dernier signe de vie.
        var signesDeVie = new List<(DateTime Ecrit, DateTime Vie)>();
        Parcourir("System", Recents("EventLog", "EventID=6008"), e =>
        {
            if (e.TimeCreated is { } ecrit && e.Properties.Select(p => p.Value).OfType<byte[]>().FirstOrDefault() is { } octets && LireSigneDeVie(octets, ecrit) is { } vie)
                signesDeVie.Add((ecrit, vie));
        });
        var liste = new List<Redemarrage>();
        Parcourir("System", Recents("Microsoft-Windows-Kernel-Power", "EventID=41"), e =>
        {
            if (e.TimeCreated is not { } date) return;
            var coupure = signesDeVie.Where(s => (s.Ecrit - date).Duration() < TimeSpan.FromMinutes(10)).Select(s => (DateTime?)s.Vie).FirstOrDefault();
            liste.Add(Interpreter41(date, e.ToXml(), coupure));
        });
        return liste;
    }

    /// <summary>Les champs sont lus par leur nom : leur nombre et leur ordre changent selon la version de Windows.</summary>
    internal static Redemarrage Interpreter41(DateTime date, string xml, DateTime? coupure)
    {
        var champs = XElement.Parse(xml).Descendants().Where(x => x.Name.LocalName == "Data" && x.Attribute("Name") is not null)
            .GroupBy(x => x.Attribute("Name")!.Value).ToDictionary(g => g.Key, g => g.First().Value.Trim());
        bool Actif(string nom) => champs.TryGetValue(nom, out var v) && v is not ("" or "0" or "0x0") && !v.Equals("false", StringComparison.OrdinalIgnoreCase);
        return new(date, Plantages.LireCode(champs.GetValueOrDefault("BugcheckCode", "")) ?? 0,
            Actif("PowerButtonTimestamp") || Actif("LongPowerButtonPressDetected"), Actif("SleepInProgress"), coupure);
    }

    /// <summary>
    /// Données jointes à l'événement 6008 : l'heure locale puis l'heure universelle, au format SYSTEMTIME (8 nombres de 2 octets).
    /// Le texte de l'événement dépend de la langue de Windows, pas ces données. Une heure incohérente est ignorée.
    /// </summary>
    internal static DateTime? LireSigneDeVie(byte[] octets, DateTime ecrit)
    {
        if (octets.Length < 16) return null;
        int Nombre(int rang) => BitConverter.ToUInt16(octets, rang * 2);
        try
        {
            var vie = new DateTime(Nombre(0), Nombre(1), Nombre(3), Nombre(4), Nombre(5), Nombre(6), DateTimeKind.Local);
            return vie <= ecrit.AddMinutes(1) && vie > ecrit.AddDays(-60) ? vie : null;
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static List<(DateTime, uint)> LireEcransBleus()
    {
        var liste = new List<(DateTime, uint)>();
        Parcourir("System", Recents("Microsoft-Windows-WER-SystemErrorReporting", "EventID=1001"), e =>
        {
            if (e.TimeCreated is { } date) liste.Add((date, Plantages.LireCode(Champ(e, 0)) ?? 0));
        });
        return liste;
    }

    private static List<Signalement> LireAffichage()
    {
        var liste = new List<Signalement>();
        var sources = string.Join(" or ", SourcesAffichage.Select(s => $"@Name='{s}'"));
        Parcourir("System", $"*[System[Provider[{sources}] and (Level=1 or Level=2 or Level=3) and {Depuis}]]", e =>
        {
            if (e.TimeCreated is { } date) liste.Add(new(date, null, e.ProviderName, e.Id, Message(e)));
        }, 500);
        // Le même rapport est écrit deux fois : à sa création, puis à son envoi. Son identifiant est le même.
        var vus = new HashSet<string>();
        Parcourir("Application", Recents("Windows Error Reporting", "EventID=1001"), e =>
        {
            if (Champ(e, 2) != "LiveKernelEvent" || e.TimeCreated is not { } date || !uint.TryParse(Champ(e, 5), System.Globalization.NumberStyles.HexNumber, null, out var code)) return;
            if (CodesPlantage.Chercher(code)?.Origine != Origine.Graphique || !vus.Add(Champ(e, 19) is { Length: > 0 } id ? id : date.Ticks.ToString())) return;
            liste.Add(new(date, code, "Rapport de Windows", 1001, $"Incident {CodesPlantage.Afficher(code)} : {CodesPlantage.Chercher(code)!.Sens}."));
        });
        // Les fichiers existent même si les rapports d'erreur sont désactivés, et leur heure est celle de l'incident.
        foreach (var v in LireFichiers(Path.Combine(Windows, "LiveKernelReports"), SearchOption.AllDirectories))
            if (CodesPlantage.Chercher(v.Code) is { Origine: Origine.Graphique } sens)
            {
                // Le rapport correspondant peut être daté du redémarrage suivant : l'heure du fichier fait foi.
                liste.RemoveAll(s => s.Source == "Rapport de Windows" && s.Code == CodesPlantage.Normaliser(v.Code) && s.Date >= v.Date.AddMinutes(-1) && s.Date < v.Date.AddDays(1));
                liste.Add(new(v.Date, v.Code, "Fichier d'incident", 0, $"Incident {CodesPlantage.Afficher(v.Code)} : {sens.Sens}.", v));
            }
        return liste;
    }

    /// <summary>Erreurs et avertissements des dix minutes qui précèdent l'arrêt, et erreurs matérielles écrites au redémarrage.</summary>
    private static List<Evenement> LireAutour(Arret a)
    {
        var liste = new List<Evenement>();
        void Noter(EventRecord e)
        {
            if (e.TimeCreated is not { } date || e.ProviderName is null or "Microsoft-Windows-DistributedCOM" or "DCOM" or "EventLog" || (e.ProviderName, e.Id) == ("Microsoft-Windows-Kernel-Power", 41)) return;
            var genre = Genre(e.ProviderName, e.Id, e.Level ?? 0);
            // Après le dernier signe de vie, seuls comptent les messages qui parlent de l'arrêt lui-même.
            if (date > a.Moment.AddMinutes(1) && genre is not (GenreEvenement.Materiel or GenreEvenement.Chaleur or GenreEvenement.SansVidage)) return;
            liste.Add(new(date, e.ProviderName, e.Id, Message(e), genre));
        }
        string Entre(string niveaux) => $"*[System[({niveaux}) and TimeCreated[@SystemTime>='{Utc(a.Moment - Avant)}' and @SystemTime<='{Utc(a.Date + Apres)}']]]";
        Parcourir("System", Entre("Level=1 or Level=2 or Level=3"), Noter, 300);
        Parcourir("Application", Entre("Level=1 or Level=2"), Noter, 100);
        return Trier(liste);
    }

    internal static GenreEvenement Genre(string source, int id, int niveau) => (source, id) switch
    {
        ("Microsoft-Windows-WHEA-Logger", _) => niveau <= 2 ? GenreEvenement.Materiel : GenreEvenement.Autre,
        ("Microsoft-Windows-Kernel-Power", 86) => GenreEvenement.Chaleur,
        ("disk", 7 or 11 or 51 or 153) or ("stornvme" or "storahci" or "iaStorAC" or "iaStorVD", 11 or 129) or ("Ntfs" or "Microsoft-Windows-Ntfs", 55) => GenreEvenement.Disque,
        ("volmgr", 46 or 161) => GenreEvenement.SansVidage,
        _ => SourcesAffichage.Contains(source, StringComparer.OrdinalIgnoreCase) ? GenreEvenement.Affichage : GenreEvenement.Autre,
    };

    private static string Champ(EventRecord e, int rang) => e.Properties.Count > rang ? e.Properties[rang].Value?.ToString()?.Trim() ?? "" : "";

    /// <summary>Texte de Windows, sur une ligne. Certains pilotes n'en fournissent pas : leurs données brutes sont affichées.</summary>
    private static string Message(EventRecord e)
    {
        string? texte = null;
        try { texte = e.FormatDescription(); }
        catch (EventLogException) { /* texte absent : données brutes ci-dessous */ }
        if (string.IsNullOrWhiteSpace(texte)) texte = string.Join(" ", e.Properties.Select(p => p.Value).OfType<string>());
        texte = string.Join(" ", texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return texte.Length == 0 ? "Aucun texte fourni." : texte.Length > 300 ? texte[..300] + "…" : texte;
    }

    private static string Utc(DateTime date) => date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
    private static string Depuis => $"TimeCreated[timediff(@SystemTime) <= {(long)TimeSpan.FromDays(Plantages.Jours).TotalMilliseconds}]";
    private static string Recents(string source, string filtre) => $"*[System[Provider[@Name='{source}'] and {filtre} and {Depuis}]]";

    private static void Parcourir(string journal, string requete, Action<EventRecord> action, int maximum = 2000)
    {
        using var lecteur = new EventLogReader(new EventLogQuery(journal, PathType.LogName, requete) { ReverseDirection = true });
        for (var n = 0; n < maximum; n++)
        {
            using var e = lecteur.ReadEvent();
            if (e is null) return;
            action(e);
        }
    }

    // ---------- Fichiers de plantage ----------

    private static string Windows => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string DossierVidages => Path.Combine(Windows, "Minidump");

    private static List<VidagePlantage> LireVidages() =>
        LireFichiers(DossierVidages, SearchOption.TopDirectoryOnly).Concat(LireFichiers(Windows, SearchOption.TopDirectoryOnly, "MEMORY.DMP")).ToList();

    private static List<VidagePlantage> LireFichiers(string dossier, SearchOption portee, string filtre = "*.dmp")
    {
        var liste = new List<VidagePlantage>();
        if (!Directory.Exists(dossier)) return liste;
        var limite = DateTime.Now.AddDays(-Plantages.Jours);
        foreach (var f in new DirectoryInfo(dossier).EnumerateFiles(filtre, portee).Where(f => f.LastWriteTime >= limite).OrderByDescending(f => f.LastWriteTime).Take(40))
        {
            try { if (VidagePlantage.Lire(f.FullName) is { } v && v.Date >= limite) liste.Add(v); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Journal.Ecrire($"Fichier de plantage {f.Name} : {ex.Message}"); }
        }
        return liste;
    }
}
