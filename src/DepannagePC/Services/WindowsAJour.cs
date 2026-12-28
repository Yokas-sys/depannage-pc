using Microsoft.Win32;

namespace DepannagePC.Services;

public sealed record EtatWindows(int Build, string Edition, bool Serveur, DateTime? DerniereMiseAJour);

/// <summary>Version de Windows encore suivie par Microsoft ou non, et date de la dernière mise à jour mensuelle.</summary>
public static class WindowsAJour
{
    internal const string PageMisesAJour = "ms-settings:windowsupdate";

    /// <summary>
    /// Fin des correctifs (dernier jour couvert). Source : learn.microsoft.com, « Windows 11 release
    /// information », lue le 21/12/2026. Une version absente de la liste est plus récente que l'appli.
    /// </summary>
    private static readonly (int Build, string Nom, DateTime FinGrandPublic, DateTime? FinEntreprise)[] Versions =
    {
        (22000, "Windows 11 21H2", new(2023, 10, 10), null),
        (22621, "Windows 11 22H2", new(2024, 10, 8), null),
        (22631, "Windows 11 23H2", new(2025, 11, 11), null),
        (26100, "Windows 11 24H2", new(2026, 10, 13), new(2027, 10, 12)),
        (26200, "Windows 11 25H2", new(2027, 10, 12), new(2028, 10, 10)),
        (28000, "Windows 11 26H1", new(2028, 3, 14), new(2029, 3, 13)),
        (26300, "Windows 11 26H2", new(2028, 10, 10), new(2029, 10, 9)),
    };

    /// <summary>Fin du programme de mises à jour prolongées de Windows 10 pour les particuliers (microsoft.com).</summary>
    private static readonly DateTime FinWindows10Prolonge = new(2027, 10, 12);

    public static List<ResultatDiagnostic> Diagnostiquer() => Evaluer(Lire(), DateTime.Today);

    /// <summary>« Windows 11 25H2 », pour l'afficher.</summary>
    public static string NomComplet()
    {
        var build = Environment.OSVersion.Version.Build;
        return Versions.FirstOrDefault(v => v.Build == build).Nom ?? $"Windows {(build >= 22000 ? 11 : 10)} (version interne {build})";
    }

    private static EtatWindows Lire()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return new(Environment.OSVersion.Version.Build, k?.GetValue("EditionID")?.ToString() ?? "",
            k?.GetValue("InstallationType")?.ToString() != "Client", DerniereMiseAJour(hklm));
    }

    /// <summary>
    /// Date d'installation de la dernière mise à jour cumulative, celle qui porte les correctifs de
    /// sécurité. Les définitions de l'antivirus, quotidiennes, ne comptent pas.
    /// </summary>
    private static DateTime? DerniereMiseAJour(RegistryKey hklm)
    {
        using var paquets = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages");
        DateTime? derniere = null;
        foreach (var nom in paquets?.GetSubKeyNames() ?? Array.Empty<string>())
        {
            if (!nom.StartsWith("Package_for_RollupFix~", StringComparison.OrdinalIgnoreCase)) continue;
            using var p = paquets!.OpenSubKey(nom);
            // 0x70 : installée ; 0x50 : installée puis remplacée par une plus récente.
            if (p?.GetValue("CurrentState") is not (0x70 or 0x50)) continue;
            if (p.GetValue("InstallTimeHigh") is not int haut || p.GetValue("InstallTimeLow") is not int bas) continue;
            var date = DateTime.FromFileTime(((long)(uint)haut << 32) | (uint)bas);
            if (derniere is null || date > derniere) derniere = date;
        }
        return derniere;
    }

    internal static List<ResultatDiagnostic> Evaluer(EtatWindows w, DateTime jour)
    {
        // Les éditions serveur et LTSC (…S) ont leur propre calendrier : seule la date des mises à jour est jugée.
        var calendrierPropre = w.Serveur || w.Edition.EndsWith("S", StringComparison.OrdinalIgnoreCase) && w.Edition.Contains("Enterprise", StringComparison.OrdinalIgnoreCase);
        var version = calendrierPropre ? null : EvaluerVersion(w, jour);
        var misesAJour = EvaluerDate(w, jour);
        return new[] { version, misesAJour }.OfType<ResultatDiagnostic>().ToList();
    }

    private static ResultatDiagnostic? EvaluerVersion(EtatWindows w, DateTime jour)
    {
        if (w.Build < 10240)
            return new(Niveau.Probleme, "Windows n'est plus protégé", "Cette version de Windows ne reçoit plus aucun correctif de sécurité. Il faut passer à Windows 11, ou changer de PC s'il n'est pas compatible.");
        if (w.Build < 22000)
        {
            const string inscription = "Dans Windows Update, choisissez « S'inscrire » aux mises à jour prolongées, ou passez à Windows 11 si le PC est compatible.";
            if (w.Build < 19045)
                return new(Niveau.Probleme, "Windows 10 trop ancien", "Cette version ne reçoit plus de correctifs. Installez les mises à jour proposées, puis passez à Windows 11 si le PC est compatible.", "Mettre à jour") { Lien = PageMisesAJour };
            if (jour > FinWindows10Prolonge)
                return new(Niveau.Probleme, "Windows 10 n'est plus protégé", "Le programme de mises à jour prolongées est terminé. Il faut passer à Windows 11, ou changer de PC s'il n'est pas compatible.", "Mettre à jour") { Lien = PageMisesAJour };
            // Windows ne dit pas simplement si le PC est inscrit ; une mise à jour récente en est le signe.
            return w.DerniereMiseAJour is { } d && (jour - d).TotalDays <= 60
                ? new(Niveau.Attention, "Windows 10 en fin de vie", $"Ce PC semble encore recevoir des correctifs, jusqu'au {FinWindows10Prolonge:dd/MM/yyyy} au plus tard. Préparez le passage à Windows 11.")
                : new(Niveau.Probleme, "Windows 10 n'est probablement plus protégé", "Sans inscription, Windows 10 ne reçoit plus de correctifs de sécurité. " + inscription, "Mettre à jour") { Lien = PageMisesAJour };
        }

        var trouvee = Versions.FirstOrDefault(v => v.Build == w.Build);
        if (trouvee.Build == 0) return new(Niveau.Ok, "Version de Windows récente", $"Windows 11, version interne {w.Build}.");
        var entreprise = w.Edition.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase) || w.Edition.StartsWith("Education", StringComparison.OrdinalIgnoreCase);
        if ((entreprise ? trouvee.FinEntreprise : trouvee.FinGrandPublic) is not { } fin)
            return new(Niveau.Attention, "Version de Windows ancienne", $"{trouvee.Nom} : passez à une version plus récente.", "Mettre à jour") { Lien = PageMisesAJour };
        if (jour > fin)
            return new(Niveau.Probleme, "Version de Windows non prise en charge", $"{trouvee.Nom} ne reçoit plus de correctifs de sécurité depuis le {fin:dd/MM/yyyy}. Installez la version suivante, gratuite : vos fichiers et vos programmes sont conservés.", "Mettre à jour") { Lien = PageMisesAJour };
        if ((fin - jour).TotalDays <= 60)
            return new(Niveau.Attention, "Fin de prise en charge prochaine de Windows", $"{trouvee.Nom} reçoit des correctifs jusqu'au {fin:dd/MM/yyyy}. Installez la version suivante avant cette date.", "Mettre à jour") { Lien = PageMisesAJour };
        return new(Niveau.Ok, "Version de Windows prise en charge", $"{trouvee.Nom}, correctifs assurés jusqu'au {fin:dd/MM/yyyy}.");
    }

    private static ResultatDiagnostic EvaluerDate(EtatWindows w, DateTime jour)
    {
        if (w.DerniereMiseAJour is not { } date)
            return new(Niveau.Info, "Date de la dernière mise à jour inconnue", "C'est normal si Windows vient d'être installé. Vérifiez dans Windows Update qu'aucune mise à jour n'est en attente.", "Vérifier") { Lien = PageMisesAJour };
        // Une mise à jour de sécurité sort chaque mois : au-delà de deux mois, il en manque au moins une.
        return (jour - date).TotalDays > 60
            ? new(Niveau.Attention, "Mises à jour en retard", $"La dernière mise à jour de sécurité date du {date:dd/MM/yyyy}, alors qu'une nouvelle est publiée chaque mois.", "Mettre à jour", "misesajour")
            : new(Niveau.Ok, "Windows à jour", $"Dernière mise à jour de sécurité installée le {date:dd/MM/yyyy}.");
    }
}
