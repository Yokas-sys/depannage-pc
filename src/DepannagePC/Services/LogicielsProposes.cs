namespace DepannagePC.Services;

/// <param name="Id">Identifiant dans le catalogue de winget.</param>
public sealed record LogicielPropose(string Id, string Nom, string Categorie, string Description);

/// <summary>
/// Logiciels courants à installer en lot, par exemple sur un PC neuf. Tous sont gratuits, connus et téléchargés par winget
/// depuis le site de leur éditeur. L'annulation depuis l'Historique les désinstalle.
/// </summary>
public static class LogicielsProposes
{
    private const string Internet = "Internet", Bureau = "Bureautique", Outils = "Outils", Multimedia = "Multimédia", Jeux = "Jeux", Securite = "Sécurité";

    public static readonly IReadOnlyList<LogicielPropose> Catalogue = new LogicielPropose[]
    {
        new("Mozilla.Firefox.fr", "Mozilla Firefox", Internet, "navigateur web"),
        new("Google.Chrome", "Google Chrome", Internet, "navigateur web"),
        new("Mozilla.Thunderbird.fr", "Mozilla Thunderbird", Internet, "messagerie électronique"),
        new("Zoom.Zoom", "Zoom", Internet, "réunions en vidéo"),
        new("TheDocumentFoundation.LibreOffice", "LibreOffice", Bureau, "textes, tableaux et présentations, compatible avec Microsoft Office"),
        new("Adobe.Acrobat.Reader.64-bit", "Adobe Acrobat Reader", Bureau, "lecture et signature de PDF"),
        new("Notepad++.Notepad++", "Notepad++", Bureau, "bloc-notes amélioré"),
        new("7zip.7zip", "7-Zip", Outils, "ouverture des fichiers compressés"),
        new("VideoLAN.VLC", "VLC", Multimedia, "lecture de toutes les vidéos et musiques"),
        new("GIMP.GIMP.3", "GIMP", Multimedia, "retouche de photos"),
        new("Audacity.Audacity", "Audacity", Multimedia, "enregistrement et montage audio"),
        new("OBSProject.OBSStudio", "OBS Studio", Multimedia, "enregistrement de l'écran et diffusion en direct"),
        new("Valve.Steam", "Steam", Jeux, "boutique et bibliothèque de jeux"),
        new("EpicGames.EpicGamesLauncher", "Epic Games", Jeux, "boutique et bibliothèque de jeux"),
        new("Discord.Discord", "Discord", Jeux, "discussions vocales et écrites"),
        new("Bitwarden.Bitwarden", "Bitwarden", Securite, "gestionnaire de mots de passe"),
    };

    /// <summary>Installe un logiciel et le note dans l'Historique. Renvoie vrai si un redémarrage est nécessaire.</summary>
    public static async Task<bool> InstallerAsync(LogicielPropose l)
    {
        Historique.VerifierDisponible();
        var code = await Winget.InstallerAsync(l.Id);
        if (!Winget.Reussi(code)) throw new InvalidOperationException(Winget.Expliquer(code));
        Historique.Ajouter(new Changement
        {
            Module = "Logiciels", Description = "Logiciel installé : " + l.Nom, Type = Historique.TypeLogicielInstalle, Donnees = { ["id"] = l.Id },
        });
        return Winget.DemandeRedemarrage(code);
    }

    /// <summary>Annulation : seul un logiciel de cette liste peut être désinstallé, quoi que contienne l'Historique.</summary>
    public static async Task DesinstallerAsync(Changement c)
    {
        var l = Catalogue.FirstOrDefault(x => x.Id == c.Donnees.GetValueOrDefault("id")) ?? throw new InvalidOperationException("Logiciel inconnu : annulation refusée par sécurité.");
        var code = await Winget.DesinstallerAsync(l.Id);
        if (!Winget.Reussi(code) && !Winget.EstAbsent(code))
            throw new InvalidOperationException($"{l.Nom} n'a pas pu être désinstallé. Fermez-le, puis réessayez, ou retirez-le depuis l'écran Logiciels installés.");
    }
}
