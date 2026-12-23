using System.Collections;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>Une mise à jour proposée par Windows Update. <paramref name="Objet"/> : l'objet de Windows, nécessaire pour l'installer.</summary>
public sealed record MiseAJourWindows(string Titre, double TailleMo, bool Facultative, bool NouvelleVersion, object Objet)
{
    /// <summary>Pour un pilote : identifiant du matériel auquel il est destiné.</summary>
    public string Materiel { get; init; } = "";
}

/// <summary>
/// Windows Update, par l'interface officielle de Windows (Windows Update Agent). Les appels bloquent :
/// ils se font toujours en arrière-plan.
/// </summary>
public static class MisesAJourWindows
{
    /// <summary>Catégorie « Upgrades » : passage à une nouvelle version de Windows.</summary>
    private const string CategorieNouvelleVersion = "3689bdc8-b205-4af4-8d4a-a63924c5e9d5";
    private const int TypePilote = 2;
    private const int Reussie = 2, ReussieAvecReserves = 3;

    public static Task<List<MiseAJourWindows>> ChercherAsync() => ChercherAsync("IsInstalled=0 and IsHidden=0 and Type='Software'");

    /// <summary>Pilotes proposés, y compris ceux que Windows range dans les mises à jour facultatives.</summary>
    public static Task<List<MiseAJourWindows>> ChercherPilotesAsync() => ChercherAsync(
        "(IsInstalled=0 and IsHidden=0 and Type='Driver') or (IsInstalled=0 and IsHidden=0 and Type='Driver' and DeploymentAction='OptionalInstallation')");

    /// <summary>Réglage du profil Total (« Bloquer les pilotes via Windows Update ») : la recherche ne trouverait rien.</summary>
    public static bool PilotesBloques() =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 0) is 1;

    private static Task<List<MiseAJourWindows>> ChercherAsync(string criteres) => Task.Run(() =>
    {
        try
        {
            var trouvees = new List<MiseAJourWindows>();
            dynamic resultat = Ouvrir().CreateUpdateSearcher().Search(criteres);
            foreach (dynamic m in (IEnumerable)resultat.Updates)
                trouvees.Add(new((string)m.Title, (double)m.MaxDownloadSize / 1e6, (bool)m.BrowseOnly, EstNouvelleVersion(m), m)
                    { Materiel = (int)m.Type == TypePilote ? (string)m.DriverHardwareID : "" });
            return trouvees;
        }
        catch (COMException ex) { throw Traduire(ex.HResult, ex); }
    });

    /// <summary>
    /// Télécharge et installe une mise à jour. Renvoie vrai si un redémarrage est nécessaire pour la terminer.
    /// </summary>
    public static Task<bool> InstallerAsync(MiseAJourWindows maj, Action<string> dire) => Task.Run(() =>
    {
        try
        {
            dynamic objet = maj.Objet, session = Ouvrir();
            if (!(bool)objet.EulaAccepted) objet.AcceptEula();
            dynamic liste = Creer("Microsoft.Update.UpdateColl");
            liste.Add(objet);

            if (!(bool)objet.IsDownloaded)
            {
                dire("Téléchargement...");
                dynamic telechargement = session.CreateUpdateDownloader();
                telechargement.Updates = liste;
                Verifier(telechargement.Download());
            }

            dire("Installation...");
            dynamic installation = session.CreateUpdateInstaller();
            if ((bool)installation.RebootRequiredBeforeInstallation) throw new InvalidOperationException("Redémarrez le PC, puis recommencez.");
            installation.Updates = liste;
            dynamic resultat = installation.Install();
            Verifier(resultat);
            return (bool)resultat.RebootRequired;
        }
        catch (COMException ex) { throw Traduire(ex.HResult, ex); }
    });

    /// <summary>Vrai si Windows attend un redémarrage pour finir une mise à jour déjà installée.</summary>
    public static bool RedemarrageEnAttente()
    {
        try { return (bool)Creer("Microsoft.Update.SystemInfo").RebootRequired; }
        catch (COMException ex) { Journal.Ecrire("Redémarrage en attente, lecture impossible : " + ex.Message); return false; }
    }

    private static dynamic Ouvrir()
    {
        dynamic session = Creer("Microsoft.Update.Session");
        session.ClientApplicationID = "DepannagePC";
        return session;
    }

    private static dynamic Creer(string nom) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(nom, throwOnError: true)!)!;

    private static bool EstNouvelleVersion(dynamic maj)
    {
        foreach (dynamic categorie in (IEnumerable)maj.Categories)
            if (CategorieNouvelleVersion.Equals((string)categorie.CategoryID, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static void Verifier(dynamic resultat)
    {
        if ((int)resultat.ResultCode is not (Reussie or ReussieAvecReserves)) throw Traduire((int)resultat.HResult);
    }

    private static InvalidOperationException Traduire(int code, Exception? origine = null) => new(Expliquer(code), origine);

    internal static string Expliquer(int code)
    {
        const string reparer = " Utilisez « Réparer Windows Update » dans l'écran Réparer Windows.";
        return unchecked((uint)code) switch
        {
            0x80072EE7 or 0x80072EFD or 0x80072EFE or 0x80072EE2 or 0x8024402C or 0x80244022 =>
                "Windows Update est injoignable : vérifiez la connexion Internet.",
            0x80070422 => "Le service Windows Update est désactivé." + reparer,
            0x8024002E or 0x8024500C => "L'accès à Windows Update est bloqué par une stratégie." + reparer,
            0x80070070 => "Espace disque insuffisant.",
            0x80240016 => "Une autre installation est en cours ou un redémarrage est attendu.",
            0x80070BC9 or 0x80070BC2 => "Redémarrez le PC, puis recommencez.",
            _ => $"Windows Update a renvoyé une erreur (code 0x{code:X8})." + reparer,
        };
    }
}
