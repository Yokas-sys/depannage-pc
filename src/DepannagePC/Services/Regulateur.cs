namespace DepannagePC.Services;

/// <summary>Un ventilateur de la carte mère dont la vitesse peut être commandée.</summary>
public sealed record EtatVentilateur(string Id, string Prise, float? Tours, float? Puissance)
{
    public bool DuProcesseur => Prise.Contains("CPU", StringComparison.OrdinalIgnoreCase);
    public string Nom { get; } = Traduire(Prise);

    /// <summary>Nom lisible d'une prise de la carte mère, par exemple « System Fan #2 ».</summary>
    internal static string Traduire(string prise)
    {
        bool Contient(params string[] mots) => mots.Any(m => prise.Contains(m, StringComparison.OrdinalIgnoreCase));
        var nom = Contient("CPU") ? "Ventilateur du processeur"
            : Contient("System", "Chassis") ? "Ventilateur du boîtier"
            : Contient("Chipset", "PCH", "Southbridge", "MOS", "VRM") ? "Ventilateur de la carte mère"
            : Contient("Auxiliary", "Extra") ? "Ventilateur auxiliaire"
            : "Ventilateur";
        var numero = string.Concat(prise.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit));
        return nom + (Contient("Optional") ? " (seconde prise)" : numero.Length > 0 ? $" n° {numero}" : "");
    }
}

public sealed record LectureVentilateurs(float? Processeur, float? CarteGraphique, IReadOnlyList<EtatVentilateur> Ventilateurs);

/// <summary>Ce dont le régulateur a besoin. Séparé du matériel réel pour vérifier la sécurité sans risquer un PC.</summary>
public interface IMaterielVentilateurs
{
    LectureVentilateurs LireVentilateurs();
    void Regler(string id, float puissance);
    /// <summary>Rétablit la gestion d'origine (BIOS).</summary>
    void Rendre(string id);
}

/// <summary>
/// Calcule la vitesse de chaque ventilateur d'après la température, toutes les deux secondes.
/// Règles de sécurité : pleine vitesse au-delà de 90 °C, retour au BIOS si une température devient
/// illisible, relance puis retour au BIOS pour un ventilateur arrêté.
/// </summary>
/// <param name="origineConnue">Faux après un arrêt brutal du service : la carte mère a perdu les réglages du BIOS jusqu'au
/// redémarrage du PC. Un ventilateur « rendu » est alors mis à pleine vitesse, seule valeur sûre.</param>
public sealed class Regulateur(IMaterielVentilateurs materiel, bool origineConnue = true)
{
    public const float TemperatureCritique = 90, FinDUrgence = 80;
    private const float PleineVitesse = 100;
    private const int CyclesSansTemperature = 3, CyclesAvantSecours = 3, CyclesAvantAbandon = 10;
    /// <summary>Montée rapide et descente lente : un ventilateur qui change sans cesse de vitesse est plus gênant qu'un ventilateur rapide.</summary>
    private const float Montee = 10, Descente = 2, Ecart = 3, Marge = 15;

    private sealed class Suivi { public float? Puissance; public float Plancher; public bool ATourne; public int Arrets; }

    private readonly Dictionary<string, Suivi> _suivis = new();
    private int _sansTemperature;
    private bool _urgence;

    /// <summary>Situation à signaler à l'utilisateur, ou null si tout va bien.</summary>
    public string? Alerte { get; private set; }

    public void Tourner(IReadOnlyCollection<ReglageVentilateur> reglages)
    {
        var lecture = materiel.LireVentilateurs();
        string? alerte = null;

        if (!EstPlausible(lecture.Processeur))
        {
            // Une lecture manquée arrive : on garde la vitesse en cours quelques secondes avant de rendre la main.
            if (++_sansTemperature < CyclesSansTemperature) return;
            RendreTout();
            // Après un arrêt brutal, un ventilateur pas encore commandé garde son ancienne vitesse, peut-être trop basse.
            if (!origineConnue)
                foreach (var v in lecture.Ventilateurs.Where(v => reglages.Any(r => r.Id == v.Id && r.Profil != ProfilVentilateur.Bios)))
                    materiel.Regler(v.Id, PleineVitesse);
            Alerte = "La température du processeur est illisible : " + (origineConnue
                ? "les ventilateurs sont gérés par le BIOS." : "les ventilateurs sont à pleine vitesse jusqu'au redémarrage du PC.");
            return;
        }
        _sansTemperature = 0;

        var processeur = lecture.Processeur!.Value;
        var plusChaud = EstPlausible(lecture.CarteGraphique) ? Math.Max(processeur, lecture.CarteGraphique!.Value) : processeur;
        _urgence = plusChaud >= TemperatureCritique || (_urgence && plusChaud > FinDUrgence);
        if (_urgence) alerte = $"Température élevée ({plusChaud:0} °C) : ventilateurs à pleine vitesse.";

        foreach (var v in lecture.Ventilateurs)
        {
            if (!_suivis.TryGetValue(v.Id, out var suivi)) _suivis[v.Id] = suivi = new();
            var reglage = reglages.FirstOrDefault(r => r.Id == v.Id);
            if (reglage is null || reglage.Profil == ProfilVentilateur.Bios)
            {
                Liberer(v.Id, suivi);
                continue;
            }
            if (v.Tours is > 0) { suivi.ATourne = true; suivi.Arrets = 0; }
            // Sans mesure de vitesse, ou si rien n'a jamais tourné, la prise est peut-être simplement vide.
            else if (suivi.ATourne && suivi.Arrets < CyclesAvantAbandon) suivi.Arrets++;

            if (suivi.Arrets >= CyclesAvantAbandon)
            {
                Liberer(v.Id, suivi);
                alerte ??= $"{v.Nom} ne tourne plus : vérifiez son branchement et la poussière. Le BIOS le gère de nouveau.";
                continue;
            }

            // Le ventilateur du processeur suit le processeur. Les autres suivent le composant le plus chaud.
            var temperature = v.DuProcesseur ? processeur : plusChaud;
            var puissance = _urgence ? PleineVitesse : Math.Max(suivi.Plancher, Suivante(suivi.Puissance, temperature, reglage));

            if (suivi.Arrets >= CyclesAvantSecours)
            {
                // Vitesse trop basse pour ce modèle : il ne redescendra plus aussi bas, sinon il s'arrêterait de nouveau.
                if (suivi.Arrets == CyclesAvantSecours) suivi.Plancher = Math.Min(PleineVitesse, (suivi.Puissance ?? 0) + Marge);
                puissance = PleineVitesse;
                alerte ??= $"{v.Nom} s'est arrêté : relance à pleine vitesse.";
            }

            if (suivi.Puissance == puissance) continue;
            materiel.Regler(v.Id, puissance);
            suivi.Puissance = puissance;
        }
        Alerte = alerte;
    }

    internal static float Suivante(float? actuelle, float temperature, ReglageVentilateur reglage)
    {
        var cible = reglage.Puissance(temperature);
        if (actuelle is not { } p) return cible;
        if (cible >= p) return Math.Min(cible, p + Montee);
        // La vitesse ne baisse que si la température a nettement baissé.
        var basse = reglage.Puissance(temperature + Ecart);
        return basse < p ? Math.Max(basse, p - Descente) : p;
    }

    private static bool EstPlausible(float? t) => t is > 0 and < 125;

    /// <summary>
    /// Rend tous les ventilateurs au BIOS. Une erreur sur l'un n'empêche pas de rendre les autres.
    /// Renvoie faux si le retour au BIOS n'est pas garanti.
    /// </summary>
    public bool RendreTout()
    {
        var tousRendus = true;
        foreach (var (id, suivi) in _suivis)
        {
            try { Liberer(id, suivi); }
            catch (Exception ex)
            {
                tousRendus = false;
                Journal.Ecrire($"Ventilateur {id} : retour au BIOS impossible : {ex.Message}");
            }
        }
        return tousRendus && origineConnue;
    }

    private void Liberer(string id, Suivi suivi)
    {
        if (suivi.Puissance is null) return;
        if (origineConnue) materiel.Rendre(id);
        else materiel.Regler(id, PleineVitesse);
        suivi.Puissance = null;
    }
}
