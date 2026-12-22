namespace DepannagePC.Services;

/// <summary>
/// Une seule opération qui modifie le PC à la fois (optimisation, annulation, démarrage) :
/// évite par exemple de lancer « Tout annuler » pendant qu'une optimisation s'applique.
/// </summary>
public static class Operations
{
    private static readonly SemaphoreSlim Verrou = new(1, 1);

    public static bool EnCours => Verrou.CurrentCount == 0;

    /// <summary>Exécute l'action si rien d'autre ne tourne ; renvoie false sinon.</summary>
    public static async Task<bool> EssayerAsync(Func<Task> action)
    {
        if (!await Verrou.WaitAsync(0)) return false;
        try { await action(); return true; }
        finally { Verrou.Release(); }
    }

    public const string MessageOccupe = "Une autre opération est en cours. Veuillez attendre qu'elle se termine.";
}
