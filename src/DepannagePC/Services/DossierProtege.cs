using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DepannagePC.Services;

/// <summary>
/// Dossier réservé aux administrateurs. Par défaut, n'importe quel compte standard peut créer des
/// fichiers dans un sous-dossier de ProgramData et en devenir propriétaire : un programme
/// malveillant pourrait alors glisser un faux historique que l'appli, en admin, exécuterait à
/// l'annulation. On impose donc des droits explicites, et tout fichier qui n'appartient pas à
/// un administrateur est mis de côté sans être lu.
/// </summary>
public static class DossierProtege
{
    private static readonly SecurityIdentifier Administrateurs = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier Systeme = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Utilisateurs = new(WellKnownSidType.BuiltinUsersSid, null);

    public static void Securiser(string dossier)
    {
        var info = new DirectoryInfo(dossier);
        if (info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            // Une jonction posée par un tiers redirigerait nos écritures ailleurs.
            MettreDeCote(info.FullName);
            info = new DirectoryInfo(dossier);
        }
        if (info.Exists && !EstDeConfiance(info.GetAccessControl().GetOwner(typeof(SecurityIdentifier))))
        {
            MettreDeCote(info.FullName);
            info = new DirectoryInfo(dossier);
        }

        var regles = new DirectorySecurity();
        regles.SetOwner(Administrateurs);
        regles.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        const InheritanceFlags heritage = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        regles.AddAccessRule(new FileSystemAccessRule(Systeme, FileSystemRights.FullControl, heritage, PropagationFlags.None, AccessControlType.Allow));
        regles.AddAccessRule(new FileSystemAccessRule(Administrateurs, FileSystemRights.FullControl, heritage, PropagationFlags.None, AccessControlType.Allow));
        regles.AddAccessRule(new FileSystemAccessRule(Utilisateurs, FileSystemRights.ReadAndExecute, heritage, PropagationFlags.None, AccessControlType.Allow));

        if (info.Exists) info.SetAccessControl(regles);
        else info.Create(regles);

        // Les fichiers déposés avant la mise sous protection ne sont pas fiables.
        foreach (var f in info.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).ToList())
        {
            try
            {
                var proprio = f is FileInfo fi ? fi.GetAccessControl().GetOwner(typeof(SecurityIdentifier))
                    : ((DirectoryInfo)f).GetAccessControl().GetOwner(typeof(SecurityIdentifier));
                if ((f.Attributes & FileAttributes.ReparsePoint) != 0 || !EstDeConfiance(proprio))
                {
                    var suspect = f.FullName + $".suspect-{DateTime.Now:yyyyMMddHHmmss}";
                    if (f is FileInfo fichier) fichier.MoveTo(suspect);
                    else ((DirectoryInfo)f).MoveTo(suspect);
                    Journal.Ecrire($"Élément non fiable mis de côté (propriétaire {proprio}) : {suspect}");
                }
            }
            catch (Exception ex) { Journal.Ecrire($"Contrôle de {f.FullName} : {ex.Message}"); }
        }
    }

    /// <summary>Vrai si le fichier appartient à un administrateur ou au système (seuls autorisés à écrire ici).</summary>
    public static bool FichierDeConfiance(string chemin)
    {
        var f = new FileInfo(chemin);
        return f.Exists && (f.Attributes & FileAttributes.ReparsePoint) == 0
            && EstDeConfiance(f.GetAccessControl().GetOwner(typeof(SecurityIdentifier)));
    }

    private static bool EstDeConfiance(IdentityReference? proprio) =>
        proprio is SecurityIdentifier s && (s == Administrateurs || s == Systeme || EstAdministrateurLocal(s));

    /// <summary>Un compte admin non élevé n'écrit pas ici : un fichier à son nom reste admissible seulement s'il est admin du PC.</summary>
    private static bool EstAdministrateurLocal(SecurityIdentifier s)
    {
        try
        {
            using var courant = WindowsIdentity.GetCurrent();
            return s == courant.User && new WindowsPrincipal(courant).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    private static void MettreDeCote(string chemin)
    {
        var cible = chemin.TrimEnd('\\') + $".suspect-{DateTime.Now:yyyyMMddHHmmss}";
        if ((new DirectoryInfo(chemin).Attributes & FileAttributes.ReparsePoint) != 0) Directory.Delete(chemin);
        else Directory.Move(chemin, cible);
        Journal.Ecrire($"Dossier non fiable mis de côté : {cible}");
    }
}
