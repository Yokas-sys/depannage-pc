using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DepannagePC.Services;

[JsonConverter(typeof(JsonStringEnumConverter<ProfilVentilateur>))]
public enum ProfilVentilateur { Bios, Silencieux, Equilibre, Performance, Personnalise }

/// <summary>Courbe d'un ventilateur : une puissance pour chaque température de <see cref="Paliers"/>.</summary>
public sealed class ReglageVentilateur
{
    public static readonly int[] Paliers = { 40, 50, 60, 70, 80 };
    /// <summary>En dessous, certains ventilateurs s'arrêtent ou ne redémarrent pas.</summary>
    public const int Minimum = 30;

    public string Id { get; set; } = "";
    public string Nom { get; set; } = "";
    public ProfilVentilateur Profil { get; set; }
    public int[] Puissances { get; set; } = Courbe(ProfilVentilateur.Equilibre);

    public static int[] Courbe(ProfilVentilateur profil) => profil switch
    {
        ProfilVentilateur.Silencieux => [30, 30, 45, 65, 90],
        ProfilVentilateur.Performance => [50, 60, 75, 90, 100],
        _ => [35, 45, 60, 80, 100],
    };

    /// <summary>Puissance pour une température, en ligne droite entre deux paliers et 100 % à partir de 90 °C.</summary>
    public float Puissance(float temperature)
    {
        var p = Normaliser(Puissances);
        if (temperature <= Paliers[0]) return p[0];
        for (var i = 1; i < Paliers.Length; i++)
            if (temperature <= Paliers[i]) return Droite(temperature, Paliers[i - 1], Paliers[i], p[i - 1], p[i]);
        return temperature >= Regulateur.TemperatureCritique ? 100 : Droite(temperature, Paliers[^1], Regulateur.TemperatureCritique, p[^1], 100);
    }

    private static float Droite(float x, float x0, float x1, float y0, float y1) => MathF.Round(y0 + (x - x0) * (y1 - y0) / (x1 - x0));

    /// <summary>
    /// Courbe toujours sûre, quoi que contienne le fichier : jamais sous le minimum, et jamais moins de
    /// ventilation quand il fait plus chaud.
    /// </summary>
    internal static int[] Normaliser(int[]? puissances)
    {
        if (puissances?.Length != Paliers.Length) return Courbe(ProfilVentilateur.Equilibre);
        var sures = new int[Paliers.Length];
        for (var i = 0; i < sures.Length; i++) sures[i] = Math.Max(Math.Clamp(puissances[i], Minimum, 100), i > 0 ? sures[i - 1] : Minimum);
        return sures;
    }
}

/// <summary>Dernier événement noté par le service, affiché par l'application.</summary>
public sealed record EtatServiceVentilateurs(DateTime Date, string? Alerte);

/// <summary>
/// Fichiers partagés entre l'application et le service, à côté du programme du service : seul un
/// administrateur peut écrire dans Program Files.
/// </summary>
public static class ReglagesVentilateurs
{
    /// <summary>Modifiable par les tests uniquement.</summary>
    internal static string Dossier { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DepannagePC.Ventilateurs");
    private static string Fichier => Path.Combine(Dossier, "reglages.json");
    private static string FichierEtat => Path.Combine(Dossier, "etat.json");

    /// <summary>Liste vide si rien n'est réglé ou si le fichier est illisible : le BIOS garde alors la main.</summary>
    public static List<ReglageVentilateur> Lire() => Lire<List<ReglageVentilateur>>(Fichier) ?? new();
    public static void Enregistrer(List<ReglageVentilateur> reglages) => Ecrire(Fichier, reglages);
    public static DateTime DateDesReglages => File.GetLastWriteTimeUtc(Fichier);

    public static EtatServiceVentilateurs? LireEtat() => Lire<EtatServiceVentilateurs>(FichierEtat);
    public static void NoterEtat(string? alerte) => Ecrire(FichierEtat, new EtatServiceVentilateurs(DateTime.Now, alerte));

    private static T? Lire<T>(string fichier) where T : class
    {
        try { return File.Exists(fichier) ? JsonSerializer.Deserialize<T>(File.ReadAllText(fichier)) : null; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Journal.Ecrire($"{Path.GetFileName(fichier)} illisible : {ex.Message}");
            return null;
        }
    }

    /// <summary>Remplace le fichier en une fois : le service ne lit jamais un réglage à moitié écrit.</summary>
    private static void Ecrire<T>(string fichier, T contenu)
    {
        var temporaire = fichier + ".tmp";
        File.WriteAllText(temporaire, JsonSerializer.Serialize(contenu));
        File.Move(temporaire, fichier, overwrite: true);
    }
}
