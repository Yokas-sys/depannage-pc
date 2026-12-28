using System.Diagnostics;
using System.Numerics;

namespace DepannagePC.Services;

public enum FinTest { Complet, Arrete, TropChaud, TemperaturePerdue }

/// <param name="Ralentissement">Perte de vitesse, en %, entre le début et la fin du test.</param>
/// <param name="Erreurs">Calculs dont le résultat était faux : signe d'un matériel instable.</param>
public sealed record ResultatTest(FinTest Fin, double Secondes, float Depart, float Maximum, double Ralentissement, long Erreurs);

public sealed record AvancementTest(double Secondes, float Temperature, float Maximum);

/// <summary>
/// Fait travailler tous les cœurs du processeur pendant quelques minutes, pour contrôler son refroidissement et sa
/// stabilité. S'arrête de lui-même dès que la température est trop élevée ou n'est plus lisible.
/// </summary>
public static class TestCharge
{
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(3);
    /// <summary>Arrêt immédiat.</summary>
    internal const float Limite = 100;
    /// <summary>Certains processeurs montent volontairement à 95 °C : l'arrêt n'a lieu que si la température s'y maintient.</summary>
    internal const float Elevee = 95;
    private const int LecturesElevees = 10, LecturesManquees = 3;

    /// <param name="lire">Température du processeur, ou null si elle est illisible.</param>
    public static async Task<ResultatTest> LancerAsync(Func<float?> lire, TimeSpan duree, TimeSpan periode, IProgress<AvancementTest>? progression, CancellationToken arret)
    {
        // Sans température, l'arrêt automatique serait impossible : le test ne commence pas.
        if (await Task.Run(lire) is not { } depart) throw new InvalidOperationException("La température du processeur est illisible : le test ne peut pas être surveillé.");
        if (depart >= Elevee) throw new InvalidOperationException($"Le processeur est déjà à {depart:0} °C. Laissez-le refroidir et vérifiez les ventilateurs avant de lancer le test.");

        var charge = new Charge();
        var releves = new List<(double Secondes, long Blocs)>();
        var (maximum, elevees, manquees) = (depart, 0, 0);
        var chrono = Stopwatch.StartNew();
        FinTest? fin = null;
        try
        {
            charge.Demarrer();
            while (fin is null)
            {
                try { await Task.Delay(periode, arret); }
                catch (OperationCanceledException) { fin = FinTest.Arrete; break; }
                var temperature = await Task.Run(lire);
                releves.Add((chrono.Elapsed.TotalSeconds, charge.Blocs));
                manquees = temperature is null ? manquees + 1 : 0;
                if (temperature is { } t)
                {
                    maximum = Math.Max(maximum, t);
                    elevees = t >= Elevee ? elevees + 1 : 0;
                    progression?.Report(new(chrono.Elapsed.TotalSeconds, t, maximum));
                }
                fin = temperature >= Limite || elevees >= LecturesElevees ? FinTest.TropChaud
                    : manquees >= LecturesManquees ? FinTest.TemperaturePerdue
                    : chrono.Elapsed >= duree ? FinTest.Complet : null;
            }
        }
        finally { charge.Arreter(); }
        return new(fin!.Value, chrono.Elapsed.TotalSeconds, depart, maximum, Ralentir(releves), charge.Erreurs);
    }

    /// <summary>Compare la vitesse du premier et du dernier quart du test. Un léger recul est normal : la fréquence maximale ne tient que quelques secondes.</summary>
    internal static double Ralentir(IReadOnlyList<(double Secondes, long Blocs)> r)
    {
        if (r.Count < 8) return 0;
        var quart = r.Count / 4;
        static double Vitesse((double Secondes, long Blocs) a, (double Secondes, long Blocs) b) => (b.Blocs - a.Blocs) / Math.Max(b.Secondes - a.Secondes, 0.001);
        var (debut, final) = (Vitesse(r[0], r[quart]), Vitesse(r[^(quart + 1)], r[^1]));
        return debut <= 0 ? 0 : Math.Clamp(100 * (1 - final / debut), 0, 100);
    }

    /// <summary>Pourquoi le test ne peut pas commencer, ou null s'il peut. Affiché avant le clic.</summary>
    internal static string? Empechement(bool pilote, bool temperatureLisible, bool secteur) =>
        !temperatureLisible ? pilote
            ? "Non disponible sur ce PC : la température du processeur n'est pas lisible, et le test ne peut pas se faire sans la surveiller."
            : "Installez d'abord le pilote proposé ci-dessus : sans lui, la température du processeur ne peut pas être surveillée pendant le test."
        : !secteur ? "Branchez l'ordinateur sur le secteur : sur batterie, le processeur est ralenti et le test ne prouverait rien."
        : null;

    public static ResultatDiagnostic Evaluer(ResultatTest r)
    {
        var mesures = $"{r.Depart:0} °C au départ, {r.Maximum:0} °C au maximum, en {r.Secondes:0} secondes.";
        if (r.Erreurs > 0)
            return new(Niveau.Probleme, "Processeur ou mémoire instable", $"{r.Erreurs} calcul(s) faux pendant le test. {mesures} Désactivez tout overclocking et tout profil XMP ou EXPO dans le BIOS, puis recommencez.")
                { Technicien = "Le processeur ou la mémoire a fait des erreurs de calcul pendant le test." };
        switch (r.Fin)
        {
            case FinTest.TropChaud:
                return new(Niveau.Probleme, "Refroidissement insuffisant", $"Test arrêté automatiquement. {mesures} Dépoussiérez le PC, vérifiez que le ventilateur du processeur tourne, puis remplacez la pâte thermique. " +
                    "Quelques processeurs récents atteignent 95 °C par conception : dans ce cas, consultez la fiche du fabricant.") { Technicien = "Le refroidissement du processeur est insuffisant." };
            case FinTest.TemperaturePerdue:
                return new(Niveau.Info, "Test interrompu", "La température du processeur n'était plus lisible. Relancez le test.");
            case FinTest.Arrete:
                return new(Niveau.Info, "Test arrêté avant la fin", mesures + " Un test complet est nécessaire pour conclure.");
        }
        if (r.Maximum >= 90 || r.Ralentissement >= 25)
            return new(Niveau.Attention, "Refroidissement juste suffisant", mesures + (r.Ralentissement >= 25 ? $" Le processeur a perdu {r.Ralentissement:0} % de sa vitesse pendant le test." : "") +
                " Un dépoussiérage est conseillé. Sur un ordinateur portable fin, ce résultat est courant.");
        return new(Niveau.Ok, "Refroidissement efficace et processeur stable", mesures);
    }

    /// <summary>Un fil de calcul par cœur. Chaque bloc a un résultat connu d'avance, ce qui révèle une erreur de calcul.</summary>
    private sealed class Charge
    {
        private readonly double _attendu = Bloc();
        private readonly List<Thread> _fils = new();
        private long _blocs, _erreurs;
        private volatile bool _arret;

        public long Blocs => Interlocked.Read(ref _blocs);
        public long Erreurs => Interlocked.Read(ref _erreurs);

        public void Demarrer()
        {
            for (var i = 0; i < Environment.ProcessorCount; i++)
            {
                // Priorité basse : la fenêtre et le bouton « Arrêter » restent réactifs.
                var fil = new Thread(Calculer) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Test de charge" };
                fil.Start();
                _fils.Add(fil);
            }
        }

        private void Calculer()
        {
            while (!_arret)
            {
                if (Bloc() != _attendu) Interlocked.Increment(ref _erreurs);
                Interlocked.Increment(ref _blocs);
            }
        }

        public void Arreter()
        {
            _arret = true;
            foreach (var fil in _fils) fil.Join();
        }

        /// <summary>
        /// Environ une milliseconde de calcul vectoriel, qui chauffe davantage le processeur qu'une simple boucle. Chaque paire
        /// de nombres tourne sur un cercle : les valeurs restent bornées, et le résultat est toujours le même.
        /// </summary>
        private static double Bloc()
        {
            var pas = new Vector<double>(0.01);
            Vector<double> x1 = Vector<double>.One, x2 = x1 * 0.9, x3 = x1 * 0.8, x4 = x1 * 0.7;
            Vector<double> y1 = Vector<double>.Zero, y2 = y1, y3 = y1, y4 = y1;
            for (var i = 0; i < 300_000; i++)
            {
                x1 -= pas * y1; x2 -= pas * y2; x3 -= pas * y3; x4 -= pas * y4;
                y1 += pas * x1; y2 += pas * x2; y3 += pas * x3; y4 += pas * x4;
            }
            return Vector.Sum(x1 + x2 + x3 + x4) + Vector.Sum(y1 + y2 + y3 + y4);
        }
    }
}
