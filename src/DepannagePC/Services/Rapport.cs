using System.IO;
using System.Management;

namespace DepannagePC.Services;

/// <summary>
/// Rapport de diagnostic à conserver ou à transmettre : une page web autonome, enregistrée sur le PC et jamais envoyée en ligne.
/// Aucun numéro de série ni nom de compte n'y figure.
/// </summary>
public static class Rapport
{
    /// <summary>Principaux composants. Une information que Windows ne donne pas est simplement absente.</summary>
    public static List<(string Nom, string Valeur)> LireMateriel()
    {
        var lignes = new List<(string, string)>();
        void Lire(string nom, string classe, Func<ManagementObject, string?> texte)
        {
            try
            {
                using var recherche = new ManagementObjectSearcher("SELECT * FROM " + classe);
                using var trouves = recherche.Get();
                var valeurs = new List<string>();
                foreach (var o in trouves.Cast<ManagementObject>())
                    using (o)
                        if (texte(o)?.Trim() is { Length: > 0 } v) valeurs.Add(v);
                if (valeurs.Count > 0) lignes.Add((nom, string.Join(", ", valeurs.Distinct())));
            }
            catch (ManagementException ex) { Journal.Ecrire($"Rapport, {nom} : {ex.Message}"); }
        }
        lignes.Add(("Windows", WindowsAJour.NomComplet()));
        Lire("Modèle", "Win32_ComputerSystem", o => $"{o["Manufacturer"]} {o["Model"]}");
        Lire("Carte mère", "Win32_BaseBoard", o => $"{o["Manufacturer"]} {o["Product"]}");
        Lire("BIOS", "Win32_BIOS", o => $"{o["SMBIOSBIOSVersion"]}" + (o["ReleaseDate"] is string d ? $" du {ManagementDateTimeConverter.ToDateTime(d):dd/MM/yyyy}" : ""));
        Lire("Processeur", "Win32_Processor", o => o["Name"]?.ToString());
        Lire("Carte graphique", "Win32_VideoController", o => o["Name"]?.ToString());
        Lire("Mémoire vive", "Win32_ComputerSystem", o => $"{Math.Round(Convert.ToDouble(o["TotalPhysicalMemory"]) / 1073741824):0} Go utilisables");
        foreach (var d in DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true }))
            lignes.Add(($"Disque {d.Name.TrimEnd('\\')}", $"{d.AvailableFreeSpace / 1e9:0} Go libres sur {d.TotalSize / 1e9:0}"));
        return lignes;
    }

    public static string EnHtml(string pc, DateTime date, IEnumerable<(string Nom, string Valeur)> materiel, IReadOnlyCollection<ResultatDiagnostic> resultats)
    {
        var page = new PageHtml($"Diagnostic de {pc}");
        page.Titre("Rapport de diagnostic").Discret($"PC {pc}, {date:dd/MM/yyyy à HH:mm}.");
        var technicien = AvisTechnicien.Raisons(resultats);
        if (technicien.Count > 0) page.Section(AvisTechnicien.Titre).Liste(technicien).Paragraphe(AvisTechnicien.Conseil);
        page.Section("Matériel").Tableau(["Élément", "Description"], materiel.Select(m => new[] { m.Nom, m.Valeur }));
        foreach (var groupe in resultats.GroupBy(r => r.Niveau).OrderByDescending(g => g.Key))
            page.Section($"{groupe.First().Etiquette} ({groupe.Count()})").Tableau(["Point vérifié", "Détail"], groupe.Select(r => new[] { r.Titre, r.Detail }));
        return page.Terminer();
    }
}
