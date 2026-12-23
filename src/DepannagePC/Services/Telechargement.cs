using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace DepannagePC.Services;

/// <summary>Le site répond, mais ne donne pas le fichier : version retirée, ou téléchargement automatique refusé.</summary>
public sealed class TelechargementRefuseException(int code) : Exception($"Le site officiel n'a pas fourni le fichier (réponse {code}).");

/// <summary>
/// Télécharge un outil officiel et vérifie son empreinte SHA-256, fixée dans le code de l'appli.
/// Un fichier modifié, tronqué ou remplacé est rejeté avant d'être ouvert.
/// </summary>
public static class Telechargement
{
    /// <summary>
    /// Renvoie le fichier vérifié, gardé ouvert : personne ne peut le modifier tant que l'appelant ne le
    /// ferme pas. Le dossier est réservé aux administrateurs. À supprimer après usage (<see cref="Supprimer"/>).
    /// </summary>
    public static async Task<FileStream> TelechargerAsync(string adresse, string sha256, string nom,
        IProgress<double>? progression = null, CancellationToken annulation = default)
    {
        Historique.Preparer();
        var dossier = Path.Combine(Historique.Dossier, "Telechargements");
        Directory.CreateDirectory(dossier);
        // Nom imprévisible : deux téléchargements ne se gênent pas.
        var fichier = Path.Combine(dossier, $"{Guid.NewGuid():N}_{nom}");
        FileStream? verrou = null;
        try
        {
            await CopierAsync(adresse, fichier, progression, annulation);
            verrou = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.Read);
            var empreinte = Convert.ToHexString(await SHA256.HashDataAsync(verrou, annulation));
            if (!empreinte.Equals(sha256, StringComparison.OrdinalIgnoreCase))
            {
                Journal.Ecrire($"{nom} : empreinte inattendue, fichier rejeté : {empreinte}");
                throw new InvalidOperationException("Le fichier téléchargé n'est pas celui attendu : il a été rejeté par sécurité.");
            }
            verrou.Position = 0;
            return verrou;
        }
        catch
        {
            verrou?.Dispose();
            try { File.Delete(fichier); } catch { /* fichier jamais créé */ }
            throw;
        }
    }

    private static async Task CopierAsync(string adresse, string fichier, IProgress<double>? progression, CancellationToken annulation)
    {
        // Large, pour les connexions lentes ; l'utilisateur peut annuler avant.
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        using var reponse = await client.GetAsync(adresse, HttpCompletionOption.ResponseHeadersRead, annulation);
        if (!reponse.IsSuccessStatusCode) throw new TelechargementRefuseException((int)reponse.StatusCode);
        var total = reponse.Content.Headers.ContentLength;
        await using var flux = await reponse.Content.ReadAsStreamAsync(annulation);
        await using var sortie = new FileStream(fichier, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var tampon = new byte[128 * 1024];
        long recus = 0, dernierPourcent = -1;
        int lus;
        while ((lus = await flux.ReadAsync(tampon, annulation)) > 0)
        {
            await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);
            recus += lus;
            // Un message par pour cent suffit : inutile de réveiller l'écran à chaque paquet.
            if (total is > 0 && 100 * recus / total.Value is var pourcent && pourcent != dernierPourcent)
                progression?.Report(dernierPourcent = pourcent);
        }
    }

    public static void Supprimer(FileStream fichier)
    {
        fichier.Dispose();
        try { File.Delete(fichier.Name); }
        catch (Exception ex) { Journal.Ecrire($"Suppression de {fichier.Name} : {ex.Message}"); }
    }
}
