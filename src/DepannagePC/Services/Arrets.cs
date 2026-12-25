namespace DepannagePC.Services;

/// <summary>Affichage : la carte graphique a cessé de répondre sans que Windows s'arrête.</summary>
public enum CauseArret { EcranBleu, Bouton, Veille, SansTrace, Affichage }

public enum GenreEvenement { Autre, Affichage, Materiel, Disque, Chaleur, SansVidage }

/// <summary>Une ligne du journal de Windows, proche d'un arrêt.</summary>
public sealed record Evenement(DateTime Date, string Source, int Id, string Message, GenreEvenement Genre = GenreEvenement.Autre)
{
    /// <summary>« disk (153) : … ». Un fichier d'incident n'a pas de numéro d'événement.</summary>
    public string Texte => (Id == 0 ? Source : $"{Source} ({Id})") + " : " + Message;
}

/// <summary>Un arrêt anormal ou un incident d'affichage, avec tout ce que Windows en a gardé.</summary>
public sealed record Arret
{
    public required CauseArret Cause { get; init; }
    /// <summary>Moment du redémarrage qui a suivi, ou de l'incident d'affichage.</summary>
    public required DateTime Date { get; init; }
    /// <summary>Dernier signe de vie avant l'arrêt, s'il est connu.</summary>
    public DateTime? Coupure { get; init; }
    public uint? Code { get; init; }
    public VidagePlantage? Vidage { get; init; }
    /// <summary>Pilote désigné par Windows. Certain au sens de Windows, mais un matériel défaillant peut l'avoir fait échouer.</summary>
    public PiloteFichier? Designe { get; init; }
    /// <summary>Pilotes ajoutés à Windows, en cours d'exécution lors du plantage : de simples indices.</summary>
    public IReadOnlyList<PiloteFichier> Presents { get; init; } = [];
    public IReadOnlyList<Evenement> Evenements { get; init; } = [];
    /// <summary>Nombre de signalements réunis dans un même incident d'affichage.</summary>
    public int Repetitions { get; init; } = 1;

    public DateTime Moment => Coupure ?? Date;
    public CodePlantage? Sens => Code is { } c ? CodesPlantage.Chercher(c) : null;
    internal bool Signale(GenreEvenement genre) => Evenements.Any(e => e.Genre == genre);

    internal bool EstGraphique => Cause == CauseArret.Affichage || Sens?.Origine == Origine.Graphique || Designe?.EstGraphique == true
                                  || Presents.Any(p => p.EstGraphique) || Signale(GenreEvenement.Affichage);
}

/// <summary>
/// Explique les arrêts anormaux d'après les traces laissées par Windows. Ici, seulement le raisonnement ;
/// la lecture des journaux et des fichiers se trouve dans <see cref="LectureArrets"/>.
/// </summary>
public static class Arrets
{
    /// <summary>Codes et boutons de l'événement 41 de Kernel-Power, d'après la documentation de Microsoft.</summary>
    internal static CauseArret Classer(uint? code, bool bouton, bool veille) =>
        code is > 0 ? CauseArret.EcranBleu : bouton ? CauseArret.Bouton : veille ? CauseArret.Veille : CauseArret.SansTrace;

    public static string Titre(Arret a) => a.Cause switch
    {
        CauseArret.EcranBleu => a.Code is { } c ? $"Écran bleu {CodesPlantage.Afficher(c)}" : "Écran bleu",
        CauseArret.Bouton => "PC éteint en maintenant le bouton",
        CauseArret.Veille => "Arrêt pendant la mise en veille",
        CauseArret.SansTrace => "Coupure sans aucune trace",
        _ => "La carte graphique a cessé de répondre" + (a.Repetitions > 1 ? $" ({a.Repetitions} signalements)" : ""),
    };

    public static string Expliquer(Arret a)
    {
        var texte = a.Cause switch
        {
            CauseArret.EcranBleu => "Windows a rencontré une erreur grave et s'est arrêté de lui-même." +
                (a.Sens is { } s ? $" Ce code oriente vers : {s.Sens}." : " Ce code n'est pas l'un des plus courants : recherchez-le sur le site de Microsoft."),
            CauseArret.Bouton => "Le bouton d'alimentation a été utilisé alors que Windows n'était pas arrêté. En général, le PC était bloqué ou l'écran était noir : la cause est à chercher juste avant.",
            CauseArret.Veille => "Le PC entrait en veille ou en sortait. La cause est souvent un pilote, le BIOS ou une batterie vide.",
            CauseArret.SansTrace => "Windows n'a rien pu enregistrer : le courant a manqué, ou le PC s'est bloqué complètement. Coupure de courant, alimentation, surchauffe et carte graphique sont les causes à vérifier.",
            _ => "Windows n'a pas été arrêté. L'écran a pu devenir noir ou se figer pendant quelques secondes, ou jusqu'au redémarrage." + (a.Sens is { } s ? $" Précision de Windows : {s.Sens}." : ""),
        };
        if (a.Designe is { } d) texte += $" Windows désigne le pilote {d.Nom}.";
        if (a.Cause != CauseArret.Affichage)
        {
            if (a.Signale(GenreEvenement.Affichage)) texte += " La carte graphique avait signalé un problème juste avant.";
            if (a.Signale(GenreEvenement.Chaleur)) texte += " Windows a signalé une température critique.";
            if (a.Signale(GenreEvenement.Materiel)) texte += " Une erreur matérielle a été enregistrée au même moment.";
            if (a.Signale(GenreEvenement.Disque)) texte += " Un disque avait signalé une erreur juste avant.";
            if (a.Signale(GenreEvenement.SansVidage)) texte += " Windows n'a pas réussi à écrire le fichier de plantage.";
        }
        return texte;
    }

    /// <summary>Informations techniques, une par ligne, pour une recherche ou un technicien.</summary>
    public static List<(string Nom, string Valeur)> Details(Arret a)
    {
        var lignes = new List<(string, string)>();
        if (a.Coupure is { } c && a.Cause != CauseArret.Affichage)
            lignes.Add(("Dernière activité", $"{c:dd/MM/yyyy HH:mm:ss}, puis redémarrage à {a.Date:HH:mm:ss}" + (a.Date.Date != c.Date ? $" le {a.Date:dd/MM/yyyy}" : "")));
        if (a.Code is { } code) lignes.Add(("Code", CodesPlantage.Afficher(code) + (a.Sens is { } s ? " " + s.Nom : "")));
        if (a.Vidage is { } v)
        {
            lignes.Add(("Paramètres", string.Join(", ", v.Parametres.Select(p => $"0x{p:X}"))));
            if (v.Allume > TimeSpan.Zero) lignes.Add(("Allumé depuis", v.Allume.TotalHours >= 1 ? $"{(int)v.Allume.TotalHours} h {v.Allume.Minutes:00} min" : $"{v.Allume.Minutes} min {v.Allume.Seconds:00} s"));
        }
        if (a.Designe is { } d) lignes.Add(("Pilote désigné", d.Affichage));
        if (a.Presents.Count > 0) lignes.Add(("Pilotes en cours d'exécution (indice)", string.Join(" ; ", a.Presents.Select(p => p.Affichage))));
        if (a.Vidage is { } f) lignes.Add(("Fichier de plantage", f.Fichier));
        return lignes;
    }

    /// <summary>« 3 arrêts anormaux et 2 incidents d'affichage en 30 jours. »</summary>
    public static string Resumer(IReadOnlyCollection<Arret> arrets, int joursCouverts)
    {
        var affichage = arrets.Count(a => a.Cause == CauseArret.Affichage);
        var nombre = arrets.Count - affichage;
        if (arrets.Count == 0)
            return joursCouverts < 7 ? "Aucun arrêt anormal, mais le journal de Windows est trop récent pour conclure."
                : $"Aucun arrêt anormal enregistré par Windows sur les {joursCouverts} derniers jours.";
        var morceaux = new List<string>();
        if (nombre > 0) morceaux.Add(nombre == 1 ? "Un arrêt anormal" : $"{nombre} arrêts anormaux");
        if (affichage > 0) morceaux.Add((affichage, nombre) switch { (1, 0) => "Un incident d'affichage", (1, _) => "un incident d'affichage", _ => $"{affichage} incidents d'affichage" });
        return string.Join(" et ", morceaux) + $" sur les {Math.Max(joursCouverts, 1)} derniers jours.";
    }

    /// <summary>« 2 fois éteint avec le bouton, 1 coupure sans trace » : résumé pour la carte du diagnostic.</summary>
    internal static string Repartir(IEnumerable<CauseArret> causes)
    {
        var liste = causes.ToList();
        static string Compter(int n, string un, string plusieurs) => n == 0 ? "" : n == 1 ? un : $"{n} {plusieurs}";
        return string.Join(", ", new[]
        {
            Compter(liste.Count(c => c == CauseArret.Bouton), "un arrêt en maintenant le bouton", "arrêts en maintenant le bouton"),
            Compter(liste.Count(c => c == CauseArret.Veille), "un arrêt pendant la mise en veille", "arrêts pendant la mise en veille"),
            Compter(liste.Count(c => c == CauseArret.SansTrace), "une coupure sans aucune trace", "coupures sans aucune trace"),
        }.Where(t => t.Length > 0));
    }

    /// <summary>
    /// Causes à vérifier, de la mieux étayée à la plus générale. Chacune cite les faits sur lesquels elle repose :
    /// aucune n'est annoncée comme certaine.
    /// </summary>
    public static List<ResultatDiagnostic> Pistes(IReadOnlyCollection<Arret> arrets)
    {
        var pistes = new List<ResultatDiagnostic>();
        var vrais = arrets.Where(a => a.Cause != CauseArret.Affichage).ToList();
        static string Fois(int n) => n == 1 ? "une fois" : $"{n} fois";

        var graphiques = arrets.Where(a => a.EstGraphique).ToList();
        if (graphiques.Count > 0)
        {
            var lies = graphiques.Count(a => a.Cause != CauseArret.Affichage);
            pistes.Add(new(graphiques.Count >= 2 || lies > 0 ? Niveau.Attention : Niveau.Conseil, "Carte graphique ou pilote d'affichage",
                $"La carte graphique ou son pilote apparaît {Fois(graphiques.Count)}" + (lies > 0 ? $", dont {Fois(lies)} lors d'un arrêt du PC" : "") + ". " +
                "Installez le pilote le plus récent depuis le site du fabricant de la carte (NVIDIA, AMD ou Intel). Si le problème persiste, retirez tout overclocking, essayez un autre câble d'écran et contrôlez la température en jeu.",
                "Voir les températures", "dashboard")
                { Technicien = lies >= 3 ? "La carte graphique est en cause dans plusieurs arrêts du PC." : null });
        }

        if (arrets.Count(a => a.Signale(GenreEvenement.Chaleur)) is > 0 and var chaleur)
            pistes.Add(new(Niveau.Probleme, "Surchauffe", $"Windows a signalé une température critique {Fois(chaleur)}. Dépoussiérez le PC et vérifiez les ventilateurs, puis lancez le test de refroidissement.", "Tester", "dashboard"));

        var materiel = vrais.Count(a => a.Signale(GenreEvenement.Materiel) || a.Sens?.Origine == Origine.Processeur);
        if (materiel > 0)
            pistes.Add(new(Niveau.Probleme, "Erreur matérielle", $"Le processeur ou un autre composant a signalé une erreur {Fois(materiel)}. Retirez tout overclocking, y compris le profil mémoire XMP ou EXPO du BIOS, puis contrôlez le refroidissement.", "Tester", "dashboard")
                { Technicien = "Des arrêts du PC s'accompagnent d'erreurs matérielles." });

        if (vrais.Count(a => a.Signale(GenreEvenement.Disque) || a.Sens?.Origine == Origine.Disque) is > 0 and var disque)
            pistes.Add(new(Niveau.Attention, "Disque", $"Un disque est mis en cause {Fois(disque)}. Sauvegardez les documents importants, consultez la santé des disques dans le diagnostic et vérifiez les câbles.", "Diagnostic", "diagnostic"));

        if (vrais.Count(a => a.Sens?.Origine == Origine.Memoire) is > 0 and var memoire)
            pistes.Add(new(Niveau.Attention, "Mémoire vive", $"Un code lié à la mémoire apparaît {Fois(memoire)}. Lancez le test de mémoire de Windows : le PC redémarre et le test dure plusieurs minutes.", "Tester la mémoire")
                { Lien = System.IO.Path.Combine(Environment.SystemDirectory, "MdSched.exe") });

        // Un pilote déjà couvert par la piste graphique n'est pas répété.
        foreach (var groupe in vrais.Where(a => a.Designe is { DeWindows: false, EstGraphique: false }).GroupBy(a => a.Designe!.Nom, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(3))
            pistes.Add(new(Niveau.Attention, $"Pilote {groupe.Key}", $"Windows le désigne {Fois(groupe.Count())}. {groupe.First().Designe!.Affichage}. Mettez à jour ou désinstallez le logiciel ou le matériel auquel il appartient.", "Voir les logiciels", "logiciels"));
        foreach (var groupe in vrais.Where(a => a.Designe is not { DeWindows: false }).SelectMany(a => a.Presents).Where(p => !p.EstGraphique)
                     .GroupBy(p => p.Nom, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() >= 2).OrderByDescending(g => g.Count()).Take(2))
            pistes.Add(new(Niveau.Conseil, $"Pilote {groupe.Key}", $"Il était en cours d'exécution lors de {groupe.Count()} écrans bleus. C'est un indice, pas une preuve. {groupe.First().Affichage}. Vérifiez si une mise à jour existe."));

        var bouton = vrais.Count(a => a.Cause == CauseArret.Bouton);
        if (bouton > 0)
            pistes.Add(new(Niveau.Conseil, "Blocage ou écran noir", $"Le PC a été éteint {Fois(bouton)} en maintenant le bouton. La prochaine fois, avant d'éteindre, appuyez sur Windows + Ctrl + Maj + B : si l'image revient, le problème vient de l'affichage. " +
                "Appuyez aussi sur Verr. Maj : si son voyant change, Windows fonctionne encore et l'écran, le câble ou la carte graphique sont à vérifier."));

        if (vrais.Count(a => a.Cause == CauseArret.Veille) is > 0 and var veille)
            pistes.Add(new(Niveau.Conseil, "Mise en veille", $"Le PC s'est arrêté {Fois(veille)} pendant une mise en veille ou un réveil. Mettez à jour le BIOS et les pilotes depuis le site du fabricant. En attendant, évitez la mise en veille.", "Voir les pilotes", "pilotes"));

        if (vrais.Count(a => a.Cause == CauseArret.SansTrace) is > 0 and var coupures)
            pistes.Add(new(coupures >= 3 ? Niveau.Attention : Niveau.Conseil, "Alimentation électrique ou blocage complet", $"Le PC s'est arrêté {Fois(coupures)} sans que Windows puisse rien enregistrer. " +
                "Écartez d'abord une coupure de courant ou une batterie vide. Essayez une autre prise, sans multiprise, puis lancez le test de refroidissement. Si les coupures surviennent en jeu, le bloc d'alimentation est à vérifier.", "Tester", "dashboard"));

        return pistes.OrderByDescending(p => p.Niveau).ToList();
    }

    public static string EnHtml(string pc, DateTime date, IEnumerable<(string Nom, string Valeur)> materiel, IReadOnlyCollection<Arret> arrets, IReadOnlyCollection<ResultatDiagnostic> pistes, int joursCouverts)
    {
        var page = new PageHtml($"Arrêts et plantages de {pc}");
        page.Titre("Arrêts et plantages").Discret($"PC {pc}, {date:dd/MM/yyyy à HH:mm}. {Resumer(arrets, joursCouverts)}");
        if (pistes.Count > 0) page.Section("Causes à vérifier").Tableau(["Cause possible", "Indices et vérifications"], pistes.Select(p => new[] { p.Titre, p.Detail }));
        page.Section("Matériel").Tableau(["Élément", "Description"], materiel.Select(m => new[] { m.Nom, m.Valeur }));
        foreach (var a in arrets)
        {
            page.Section($"{a.Moment:dd/MM/yyyy à HH:mm} : {Titre(a)}").Paragraphe(Expliquer(a));
            if (Details(a) is { Count: > 0 } details) page.Tableau(["Information", "Valeur"], details.Select(d => new[] { d.Nom, d.Valeur }));
            if (a.Evenements.Count > 0) page.Tableau(["Heure", "Événement proche"], a.Evenements.Select(e => new[] { $"{e.Date:HH:mm:ss}", e.Texte }));
        }
        return page.Terminer();
    }
}
