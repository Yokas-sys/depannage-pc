namespace DepannagePC.Services;

/// <summary>Logiciel abîmé à désinstaller complètement, puis à réinstaller.</summary>
public sealed class LogicielAReinstaller
{
    public string Nom { get; set; } = "";
    /// <summary>Identifiant dans le catalogue de winget ; null si le logiciel n'y est pas.</summary>
    public string? IdWinget { get; set; }
    public string? Site { get; set; }
    /// <summary>Vrai dès que la désinstallation a été constatée.</summary>
    public bool Retire { get; set; }
}

/// <summary>
/// Réinstallation propre. La liste est enregistrée avec le parcours : certains désinstalleurs demandent
/// un redémarrage, et il ne faut pas oublier de remettre le logiciel ensuite.
/// </summary>
public static class Reinstallation
{
    /// <summary>Hors parcours, la liste ne vit que le temps de la session.</summary>
    private static readonly List<LogicielAReinstaller> HorsParcours = new();

    private static List<LogicielAReinstaller> Liste => Parcours.Courant?.AReinstaller ?? HorsParcours;

    public static IReadOnlyList<LogicielAReinstaller> EnAttente => Liste.ToList();

    /// <summary>Prépare la réinstallation : l'identifiant se cherche avant de désinstaller, winget ne le retrouverait plus après.</summary>
    public static async Task<LogicielAReinstaller> PreparerAsync(ProgrammeInstalle programme) => new()
    {
        Nom = programme.Nom, Site = programme.Site, IdWinget = await Winget.TrouverIdAsync(programme.Nom),
    };

    public static void Ajouter(LogicielAReinstaller logiciel)
    {
        Liste.RemoveAll(l => l.Nom.Equals(logiciel.Nom, StringComparison.OrdinalIgnoreCase));
        Liste.Add(logiciel);
        Parcours.Enregistrer();
    }

    public static void Oublier(LogicielAReinstaller logiciel)
    {
        Liste.Remove(logiciel);
        Parcours.Enregistrer();
    }

    /// <summary>
    /// Compare la liste aux programmes présents : note les désinstallations faites, et retire les logiciels
    /// réinstallés entre-temps, par exemple depuis le site de l'éditeur.
    /// </summary>
    public static void Suivre(IReadOnlyCollection<ProgrammeInstalle> actuels)
    {
        if (Liste.Count == 0) return;
        foreach (var l in EnAttente)
        {
            var absent = RetraitLogiciels.Comparer(new[] { new LogicielNote(l.Nom, l.Site) }, actuels).Count > 0;
            if (absent) l.Retire = true;
            else if (l.Retire) Terminer(l);
        }
        Parcours.Enregistrer();
    }

    /// <summary>Réinstalle la dernière version avec winget. Lève une exception, message clair à l'appui, en cas d'échec.</summary>
    public static async Task ReinstallerAsync(LogicielAReinstaller logiciel)
    {
        var code = await Winget.InstallerAsync(logiciel.IdWinget ?? throw new InvalidOperationException("Ce logiciel n'est pas dans le catalogue de winget."));
        if (!Winget.Reussi(code)) throw new InvalidOperationException(Winget.Expliquer(code));
        Terminer(logiciel);
    }

    private static void Terminer(LogicielAReinstaller logiciel)
    {
        Oublier(logiciel);
        Journal.Ecrire("Logiciel réinstallé : " + logiciel.Nom);
        Parcours.Noter(Note(logiciel.Nom));
    }

    /// <summary>Phrase du bilan. Elle sert aussi à ne pas compter ce logiciel parmi ceux qui ont été retirés.</summary>
    internal static string Note(string nom) => "Logiciel réinstallé proprement : " + nom;
}
