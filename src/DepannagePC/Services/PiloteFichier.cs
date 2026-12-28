using System.Diagnostics;
using System.IO;

namespace DepannagePC.Services;

/// <summary>Un pilote cité par un plantage, décrit en clair d'après son fichier sur ce PC.</summary>
public sealed record PiloteFichier(string Nom, string Description, string Editeur, string Version, DateTime? Date, bool DeWindows)
{
    private static readonly string[] Graphiques = ["nvlddmkm", "amdkmdag", "atikmdag", "atikmpag", "igdkmd", "igfx"];

    public bool EstGraphique => Graphiques.Any(g => Nom.StartsWith(g, StringComparison.OrdinalIgnoreCase));

    /// <summary>« nvlddmkm.sys (NVIDIA Windows Kernel Mode Driver, NVIDIA Corporation, version 32.0, du 03/11/2026) »</summary>
    public string Affichage
    {
        get
        {
            var details = new[] { Description, Editeur, Version.Length > 0 ? "version " + Version : "", Date is { } d ? $"du {d:dd/MM/yyyy}" : "" }.Where(t => t.Length > 0).ToList();
            return details.Count == 0 ? Nom : $"{Nom} ({string.Join(", ", details)})";
        }
    }

    /// <summary>Pilotes de base présents dans presque tous les plantages, si leur fichier ne peut pas être lu.</summary>
    private static readonly HashSet<string> Noyau = new(StringComparer.OrdinalIgnoreCase)
        { "ntoskrnl.exe", "hal.dll", "win32k.sys", "win32kbase.sys", "win32kfull.sys", "dxgkrnl.sys", "dxgmms2.sys", "watchdog.sys", "ndis.sys", "tcpip.sys", "storport.sys", "ntfs.sys", "fltmgr.sys", "wdf01000.sys", "acpi.sys" };

    public static PiloteFichier Decrire(PiloteCharge p)
    {
        try
        {
            if (Trouver(p.Chemin) is { } fichier)
            {
                var v = FileVersionInfo.GetVersionInfo(fichier);
                var editeur = v.CompanyName?.Trim() ?? "";
                return new(p.Nom, v.FileDescription?.Trim() ?? "", editeur, v.ProductVersion?.Trim() ?? "", File.GetLastWriteTime(fichier),
                    editeur.Contains("Microsoft", StringComparison.OrdinalIgnoreCase));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { Journal.Ecrire($"Pilote {p.Nom} : {ex.Message}"); }
        // « dump_… » : copie d'un pilote de disque, faite par Windows pour écrire le fichier de plantage.
        return new(p.Nom, "", "", "", null, Noyau.Contains(p.Nom) || p.Nom.StartsWith("dump_", StringComparison.OrdinalIgnoreCase));
    }

    private static string? Trouver(string chemin)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var systeme = Environment.SystemDirectory;
        var complet = chemin.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase) ? Path.Combine(windows, chemin[12..])
            : chemin.StartsWith(@"\??\") ? chemin[4..] : null;
        // Le chemin vient d'un fichier : seul un disque de ce PC est accepté, jamais une adresse réseau.
        if (complet is not null && !(complet.Length > 2 && char.IsAsciiLetter(complet[0]) && complet[1] == ':')) complet = null;
        var nom = Path.GetFileName(chemin);
        return new[] { complet, Path.Combine(systeme, "drivers", nom), Path.Combine(systeme, nom) }.OfType<string>().FirstOrDefault(File.Exists);
    }
}
