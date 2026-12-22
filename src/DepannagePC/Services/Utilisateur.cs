using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace DepannagePC.Services;

/// <summary>
/// Le compte dont la session est ouverte à l'écran. L'appli tourne en administrateur : si la
/// personne a un compte standard et que l'on s'élève avec un autre compte (le tien, quand tu
/// dépannes), HKCU et le dossier Démarrage seraient ceux de l'admin. On vise donc toujours le
/// compte de la session, via HKEY_USERS\&lt;SID&gt;.
/// </summary>
public static class Utilisateur
{
    private sealed record Infos(string Sid, string Nom, bool EstAutreCompte, string? DossierProfil);

    private static readonly Lazy<Infos> Courant = new(Detecter);

    /// <summary>SID du compte de la session interactive.</summary>
    public static string Sid => Courant.Value.Sid;
    public static string Nom => Courant.Value.Nom;
    /// <summary>Vrai quand l'appli a été élevée avec un autre compte que celui de la session.</summary>
    public static bool EstAutreCompte => Courant.Value.EstAutreCompte;
    public static string? DossierProfil => Courant.Value.DossierProfil;

    /// <summary>Compte qui exécute réellement l'appli (l'administrateur qui a validé l'élévation).</summary>
    public static string NomCompteExecution => WindowsIdentity.GetCurrent().Name;

    /// <summary>
    /// Traduit une ruche « utilisateur » vers HKEY_USERS\&lt;SID de la session&gt;.
    /// Les autres ruches sont renvoyées telles quelles.
    /// </summary>
    public static (RegistryHive ruche, string cle) Cibler(RegistryHive ruche, string cle) =>
        ruche == RegistryHive.CurrentUser ? (RegistryHive.Users, Sid + "\\" + cle) : (ruche, cle);

    /// <summary>Dossier Démarrage du compte de la session.</summary>
    public static string DossierDemarrage()
    {
        if (!EstAutreCompte) return Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        try
        {
            using var hku = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
            using var dossiers = hku.OpenSubKey(Sid + @"\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
            var brut = dossiers?.GetValue("Startup", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            if (brut is not null && DossierProfil is not null)
                return brut.Replace("%USERPROFILE%", DossierProfil, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) { Journal.Ecrire("Dossier Démarrage de la session : " + ex.Message); }
        return DossierProfil is null ? "" : Path.Combine(DossierProfil, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
    }

    private static Infos Detecter()
    {
        using var moi = WindowsIdentity.GetCurrent();
        var monSid = moi.User!.Value;
        var sid = SidDeLaSession() ?? monSid;
        if (!RucheChargee(sid)) sid = monSid;   // session sans profil chargé (service, tâche) : on garde le compte courant
        var nom = sid;
        try { nom = new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value; } catch { }
        var infos = new Infos(sid, nom, !string.Equals(sid, monSid, StringComparison.OrdinalIgnoreCase), ProfilDe(sid));
        Journal.Ecrire(infos.EstAutreCompte
            ? $"Session de {infos.Nom}, application exécutée avec {moi.Name} : les réglages utilisateur visent {infos.Nom}."
            : $"Compte visé : {infos.Nom}");
        return infos;
    }

    /// <summary>
    /// Compte ouvert dans notre session Windows (le bureau affiché), lu auprès des services
    /// Bureau à distance : aucun accès aux processus d'un autre compte n'est nécessaire.
    /// </summary>
    private static string? SidDeLaSession()
    {
        try
        {
            var session = Process.GetCurrentProcess().SessionId;
            var nom = InfoSession(session, WtsUserName);
            var domaine = InfoSession(session, WtsDomainName);
            if (string.IsNullOrEmpty(nom)) return null;
            var compte = new NTAccount(string.IsNullOrEmpty(domaine) ? nom : domaine + "\\" + nom);
            return ((SecurityIdentifier)compte.Translate(typeof(SecurityIdentifier))).Value;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Lecture du compte de la session : " + ex.Message);
            return null;
        }
    }

    private static string? InfoSession(int session, int classe)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, session, classe, out var tampon, out _)) return null;
        try { return Marshal.PtrToStringUni(tampon); }
        finally { WTSFreeMemory(tampon); }
    }

    private static bool RucheChargee(string sid)
    {
        try
        {
            using var hku = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
            using var cle = hku.OpenSubKey(sid);
            return cle is not null;
        }
        catch { return false; }
    }

    private static string? ProfilDe(string sid)
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var cle = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid);
            return cle?.GetValue("ProfileImagePath") as string;
        }
        catch { return null; }
    }

    private const int WtsUserName = 5;
    private const int WtsDomainName = 7;

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(IntPtr serveur, int session, int classe, out IntPtr tampon, out int octets);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memoire);
}
