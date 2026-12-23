using System.ComponentModel;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Une installation à l'écran, avec son résultat : mise à jour de Windows, d'un logiciel, ou nouveau logiciel.</summary>
public sealed class LigneInstallation(string nom, string detail, Func<Action<string>, Task<bool>> installer) : INotifyPropertyChanged
{
    private const string Neutre = "#C3C9D4", Reussie = "#4ADE80", Ratee = "#FBBF24";

    public string Nom => nom;
    public string Detail => detail;
    public bool Selectionne { get; set; } = true;
    public string Etat { get; private set; } = "";
    public string Couleur { get; private set; } = Neutre;
    public bool Installee { get; private set; }
    /// <summary>Ce qui est installé ne se coche plus ; après un échec, la ligne peut être réessayée.</summary>
    public bool Modifiable => !Installee;
    /// <summary>Début de la phrase du journal et du bilan.</summary>
    public string Note { get; init; } = "Mise à jour installée";

    public event PropertyChangedEventHandler? PropertyChanged;

    public static LigneInstallation De(MiseAJourWindows m) => new(m.Titre,
        "Windows" + (m.Facultative ? "  ·  facultative" : "") + (m.TailleMo >= 1 ? $"  ·  {m.TailleMo:0} Mo au maximum" : ""),
        dire => MisesAJourWindows.InstallerAsync(m, dire)) { Selectionne = !m.Facultative };

    public static LigneInstallation De(PaquetWinget p) => new(p.Nom, $"Logiciel  ·  version {p.Version} vers {p.Disponible}" +
        (p.VersionMajeure ? "  ·  nouvelle version majeure : vérifiez d'abord la licence et la compatibilité" : ""), async dire =>
    {
        dire("Téléchargement et installation...");
        var code = await Winget.MettreAJourAsync(p);
        return Winget.Reussi(code) ? Winget.DemandeRedemarrage(code) : throw new InvalidOperationException(Winget.Expliquer(code));
    }) { Selectionne = !p.VersionMajeure };

    public static LigneInstallation De(LogicielPropose l, bool installe)
    {
        var ligne = new LigneInstallation(l.Nom, l.Categorie + "  ·  " + l.Description, async dire =>
        {
            dire("Téléchargement et installation...");
            return await LogicielsProposes.InstallerAsync(l);
        }) { Selectionne = false, Note = "Logiciel installé" };
        if (installe) (ligne.Installee, ligne.Etat, ligne.Couleur) = (true, "Déjà installé", Neutre);
        return ligne;
    }

    /// <summary>Installe et affiche le résultat sur la ligne. Renvoie vrai si un redémarrage est nécessaire.</summary>
    public async Task<bool> InstallerAsync()
    {
        try
        {
            var redemarrer = await installer(texte => Afficher(texte, Neutre));
            (Installee, Selectionne) = (true, false);
            Afficher(redemarrer ? "Installation à terminer par un redémarrage" : "Installation réussie", Reussie);
            Journal.Ecrire($"{Note} : {nom}");
            Parcours.Noter($"{Note} : {nom}");
            return redemarrer;
        }
        catch (Exception ex)
        {
            Afficher("Échec. " + ex.Message, Ratee);
            Journal.Ecrire($"Installation de « {nom} » : {ex.Message}");
            return false;
        }
    }

    /// <summary>Installe les lignes une par une. Un arrêt demandé laisse finir celle en cours : l'interrompre pourrait l'endommager.</summary>
    public static async Task<bool> InstallerToutAsync(IReadOnlyList<LigneInstallation> choix, string quoi, Action<string> dire, Func<bool> arreter)
    {
        var redemarrer = false;
        for (var i = 0; i < choix.Count && !arreter(); i++)
        {
            dire($"{quoi} {i + 1} sur {choix.Count} : {choix[i].Nom}");
            redemarrer |= await choix[i].InstallerAsync();
        }
        return redemarrer;
    }

    private void Afficher(string etat, string couleur)
    {
        (Etat, Couleur) = (etat, couleur);
        PropertyChanged?.Invoke(this, new(null));   // null : toute la ligne est à relire
    }
}
