using System.Diagnostics.Eventing.Reader;

namespace DepannagePC.Services;

public enum GenrePlantage { EcranBleu, ArretBrutal, MaterielGrave, MaterielCorrige, Appli }

/// <summary>Un incident lu dans les journaux de Windows. Info : code d'écran bleu ou nom du programme.</summary>
public sealed record Incident(GenrePlantage Genre, DateTime Date, string Info = "");

/// <summary>
/// Plantages des 30 derniers jours, lus dans les journaux d'événements de Windows (lecture seule).
/// </summary>
public static class Plantages
{
    public const int Jours = 30;

    /// <summary>Explication courte des codes d'écran bleu les plus fréquents.</summary>
    private static readonly Dictionary<uint, string> CodesConnus = new()
    {
        [0x0A] = "souvent un pilote",
        [0x1A] = "souvent la mémoire vive",
        [0x1E] = "souvent un pilote",
        [0x3B] = "souvent un pilote ou un fichier Windows endommagé",
        [0x50] = "souvent la mémoire vive ou un pilote",
        [0x7A] = "souvent le disque",
        [0x7B] = "Windows n'a pas pu accéder au disque de démarrage",
        [0x7E] = "souvent un pilote",
        [0x9F] = "souvent un pilote qui gère mal la mise en veille",
        [0xC2] = "souvent un pilote",
        [0xD1] = "souvent un pilote, réseau par exemple",
        [0xEF] = "un composant vital de Windows s'est arrêté",
        [0xF4] = "souvent le disque ou un fichier Windows endommagé",
        [0x101] = "souvent le processeur, une surchauffe ou un overclocking",
        [0x116] = "souvent la carte graphique ou son pilote",
        [0x119] = "souvent la carte graphique ou son pilote",
        [0x124] = "erreur matérielle : processeur, mémoire, alimentation ou overclocking",
        [0x133] = "souvent un pilote ou le disque",
        [0x139] = "souvent un pilote ou la mémoire vive",
        [0x154] = "souvent le disque ou la mémoire vive",
    };

    public static List<ResultatDiagnostic> Diagnostiquer() => Evaluer(Lire(), JoursCouverts("System"));

    /// <summary>Le journal a une taille limitée et peut avoir été vidé : on dit sur combien de jours il porte vraiment.</summary>
    private static int JoursCouverts(string journal)
    {
        using var lecteur = new EventLogReader(new EventLogQuery(journal, PathType.LogName));
        using var premier = lecteur.ReadEvent();
        return premier?.TimeCreated is { } date ? (int)Math.Clamp((DateTime.Now - date).TotalDays, 0, Jours) : 0;
    }

    private static List<Incident> Lire()
    {
        var liste = new List<Incident>();
        Parcourir("System", "Microsoft-Windows-WER-SystemErrorReporting", "EventID=1001", e =>
            liste.Add(new(GenrePlantage.EcranBleu, Date(e), Propriete(e, 0))));
        // Un écran bleu laisse souvent deux traces : le rapport ci-dessus et l'arrêt brutal avec son code.
        // On garde la source la plus complète, sans les additionner.
        var arretsAvecCode = new List<Incident>();
        Parcourir("System", "Microsoft-Windows-Kernel-Power", "EventID=41", e =>
        {
            var code = Propriete(e, 0);
            if (LireCode(code) is null or 0) liste.Add(new(GenrePlantage.ArretBrutal, Date(e)));
            else arretsAvecCode.Add(new(GenrePlantage.EcranBleu, Date(e), code));
        });
        if (arretsAvecCode.Count > liste.Count(i => i.Genre == GenrePlantage.EcranBleu))
        {
            liste.RemoveAll(i => i.Genre == GenrePlantage.EcranBleu);
            liste.AddRange(arretsAvecCode);
        }
        // Niveaux 1 et 2 : critique et erreur ; 3 : erreur rattrapée par le matériel.
        Parcourir("System", "Microsoft-Windows-WHEA-Logger", "(Level=1 or Level=2 or Level=3)", e =>
            liste.Add(new(e.Level == 3 ? GenrePlantage.MaterielCorrige : GenrePlantage.MaterielGrave, Date(e))));
        Parcourir("Application", "Application Error", "EventID=1000", e =>
            liste.Add(new(GenrePlantage.Appli, Date(e), Propriete(e, 0))));
        Parcourir("Application", "Application Hang", "EventID=1002", e =>
            liste.Add(new(GenrePlantage.Appli, Date(e), Propriete(e, 0))));
        return liste;
    }

    private static DateTime Date(EventRecord e) => e.TimeCreated ?? DateTime.Now;

    private static string Propriete(EventRecord e, int rang) =>
        e.Properties.Count > rang ? e.Properties[rang].Value?.ToString()?.Trim() ?? "" : "";

    private static void Parcourir(string journal, string source, string filtre, Action<EventRecord> action)
    {
        var duree = (long)TimeSpan.FromDays(Jours).TotalMilliseconds;
        var requete = $"*[System[Provider[@Name='{source}'] and {filtre} and TimeCreated[timediff(@SystemTime) <= {duree}]]]";
        using var lecteur = new EventLogReader(new EventLogQuery(journal, PathType.LogName, requete) { ReverseDirection = true });
        // Plafond : un programme qui plante en boucle peut remplir le journal.
        for (var n = 0; n < 2000; n++)
        {
            using var e = lecteur.ReadEvent();
            if (e is null) return;
            action(e);
        }
    }

    /// <summary>Lit « 0x0000009f (0x..., ...) » ou « 159 ».</summary>
    internal static uint? LireCode(string texte)
    {
        var premier = texte.Split(' ', 2)[0];
        if (premier.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(premier[2..], System.Globalization.NumberStyles.HexNumber, null, out var hexa) ? hexa : null;
        return uint.TryParse(premier, out var valeur) ? valeur : null;
    }

    internal static List<ResultatDiagnostic> Evaluer(IReadOnlyCollection<Incident> incidents, int joursCouverts = Jours)
    {
        var resultats = new List<ResultatDiagnostic>();
        List<Incident> De(GenrePlantage g) => incidents.Where(i => i.Genre == g).ToList();

        var bleus = De(GenrePlantage.EcranBleu);
        if (bleus.Count > 0)
        {
            var codes = bleus.GroupBy(b => LireCode(b.Info)).Where(g => g.Key is not null)
                .OrderByDescending(g => g.Count()).Take(3)
                .Select(g => $"code 0x{g.Key:X}" + (CodesConnus.TryGetValue(g.Key!.Value, out var sens) ? $" ({sens})" : "")).ToList();
            resultats.Add(new(bleus.Count >= 2 ? Niveau.Probleme : Niveau.Attention,
                bleus.Count == 1 ? "Un écran bleu ce mois-ci" : $"{bleus.Count} écrans bleus en {Jours} jours",
                $"Le dernier date du {bleus.Max(b => b.Date):dd/MM/yyyy}." +
                (codes.Count > 0 ? " Causes possibles : " + string.Join(" ; ", codes) + "." : "") +
                " Réparez d'abord les fichiers de Windows, puis mettez à jour les pilotes.", "Réparer", "repair")
                { Technicien = bleus.Count >= 3 ? $"Windows a planté {bleus.Count} fois en {Jours} jours. Si les réparations ne suffisent pas, la cause est peut-être matérielle." : null });
        }

        var graves = De(GenrePlantage.MaterielGrave);
        var corrigees = De(GenrePlantage.MaterielCorrige);
        if (graves.Count > 0)
            resultats.Add(new(Niveau.Probleme, "Erreurs matérielles graves",
                $"Windows en a enregistré {graves.Count} en {Jours} jours, la dernière le {graves.Max(g => g.Date):dd/MM/yyyy}. " +
                "Causes fréquentes : overclocking, surchauffe, mémoire vive ou alimentation. Sauvegardez vos données et faites vérifier le PC.") { Technicien = "Windows a enregistré des erreurs matérielles graves." });
        else if (corrigees.Count >= 50)
            resultats.Add(new(Niveau.Attention, "Erreurs matérielles mineures répétées",
                $"{corrigees.Count} erreurs corrigées automatiquement en {Jours} jours. Elles sont souvent sans gravité. Si le PC est instable, désactivez tout overclocking et mettez à jour les pilotes."));

        var arrets = De(GenrePlantage.ArretBrutal);
        if (arrets.Count >= 3)
            resultats.Add(new(Niveau.Attention, $"{arrets.Count} arrêts brutaux en {Jours} jours",
                "Le PC s'est éteint sans passer par « Arrêter ». C'est normal après un arrêt forcé avec le bouton ou une coupure de courant. Dans les autres cas, vérifiez l'alimentation et la température."));

        var applis = De(GenrePlantage.Appli).Where(a => a.Info.Length > 0)
            .GroupBy(a => a.Info, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= 3).OrderByDescending(g => g.Count()).ToList();
        if (applis.Count > 0)
            resultats.Add(new(Niveau.Attention, applis.Count == 1 ? "Un programme plante souvent" : $"{applis.Count} programmes plantent souvent",
                string.Join(", ", applis.Take(4).Select(g => $"{g.Key} ({g.Count()} fois, dernière le {g.Max(a => a.Date):dd/MM})")) +
                $" en {Jours} jours. Si le problème persiste, mettez à jour ou réinstallez le programme concerné."));

        if (resultats.Count == 0)
            resultats.Add(joursCouverts < 7
                ? new(Niveau.Info, "Historique des plantages insuffisant", "Aucun plantage préoccupant, mais le journal de Windows est trop récent pour conclure : Windows vient d'être installé, ou le journal a été vidé.")
                : new(Niveau.Ok, "PC stable", $"Aucun plantage préoccupant enregistré par Windows sur les {joursCouverts} derniers jours."));
        return resultats;
    }
}
