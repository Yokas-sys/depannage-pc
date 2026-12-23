using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

public partial class ReseauPage : UserControl
{
    private bool _verifie;

    public ReseauPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (!_verifie) await VerifierAsync(); };
    }

    // ---------- Vérification ----------

    private async Task VerifierAsync(string? resultat = null)
    {
        _verifie = true;
        Activer(false);
        Statut.Text = "Vérification de la connexion...";
        try
        {
            // Sur cet écran, un bouton « Voir » qui ramène au même écran n'aurait pas de sens.
            var resultats = (await Task.Run(Reseau.DiagnostiquerAsync)).Select(r => r.Page == Reseau.Page ? r with { Action = null } : r)
                .OrderByDescending(r => r.Niveau).ToList();
            Cartes.Resultats = resultats;
            Statut.Text = "Mesure des services DNS...";
            await MesurerDnsAsync();
            Statut.Text = resultat ?? Resumer(resultats);
        }
        catch (Exception ex)
        {
            Statut.Text = "La vérification n'a pas abouti : " + ex.Message;
            Journal.Ecrire("Réseau, vérification : " + ex);
        }
        finally { Activer(true); }
    }

    internal static string Resumer(IReadOnlyCollection<ResultatDiagnostic> resultats) =>
        resultats.Count(r => r.Niveau is Niveau.Probleme or Niveau.Attention) switch
        {
            0 => "Aucun problème détecté.",
            1 => "Un point à vérifier.",
            var n => $"{n} points à vérifier.",
        };

    private async Task MesurerDnsAsync()
    {
        var mesures = await Task.Run(async () => Reseau.CarteUtilisee() is { } carte ? await ServeurDns.MesurerAsync(carte) : new());
        ListeDns.ItemsSource = mesures;
        ConseilDns.Text = mesures.Count == 0 ? "Connectez le PC au réseau pour comparer les services." : ServeurDns.Conseiller(mesures);
    }

    private void Activer(bool actif) => BoutonVerifier.IsEnabled = Reparations.IsEnabled = ListeDns.IsEnabled = Cartes.IsEnabled = actif;

    private async void Verifier_Click(object s, RoutedEventArgs e) => await VerifierAsync();
    private async void Cartes_Corrige(object? s, EventArgs e) => await VerifierAsync();

    // ---------- Réparations ----------

    /// <summary>Exécute une modification, puis revérifie la connexion pour montrer le résultat réel.</summary>
    private async Task AgirAsync(string enCours, Func<Task<string>> action)
    {
        Activer(false);
        Statut.Text = enCours;
        var resultat = "";
        try
        {
            if (!await Operations.EssayerAsync(async () => resultat = await action())) resultat = Operations.MessageOccupe;
        }
        catch (Exception ex)
        {
            resultat = "L'opération n'a pas abouti. " + ex.Message;
            Journal.Ecrire("Réseau : " + ex);
        }
        await VerifierAsync(resultat);
    }

    private static bool Confirmer(string titre, string texte) =>
        MessageBox.Show(texte, titre, MessageBoxButton.OKCancel, MessageBoxImage.Information) == MessageBoxResult.OK;

    private async void Simple_Click(object s, RoutedEventArgs e) => await AgirAsync("Réparation simple en cours...", async () =>
    {
        await ReparationReseau.SimpleAsync(t => Statut.Text = t);
        Parcours.Noter("Connexion réseau renouvelée");
        return "Réparation simple terminée. L'état actuel de la connexion est affiché ci-dessous.";
    });

    private async void Complete_Click(object s, RoutedEventArgs e)
    {
        if (await Task.Run(Organisation.GereCePc)) { MessageBox.Show(Organisation.Refus, "Réparation complète"); return; }
        var fixes = await Task.Run(ReparationReseau.AdressesManuelles);
        if (!Confirmer("Réparation complète",
                "Les composants réseau de Windows sont remis à neuf. Un redémarrage est nécessaire.\n\n" +
                "Un VPN ou un antivirus peut demander à être réinstallé ensuite. Les mots de passe Wi-Fi sont conservés.\n\n" +
                (fixes.Count > 0 ? "Notez ces réglages saisis manuellement, qui seront effacés :\n" + string.Join("\n", fixes) + "\n\n" : "") +
                "Cette réparation ne s'annule pas depuis l'Historique : un point de restauration est créé au préalable.")) return;
        await AgirAsync("Création d'un point de restauration...", async () =>
        {
            if (!await Dialogues.PointRestaurationAsync("réparation du réseau")) return "Réparation annulée. Rien n'a été modifié.";
            foreach (var f in fixes) Journal.Ecrire("Réglage réseau manuel avant réinitialisation : " + f);
            await ReparationReseau.CompleteAsync(t => Statut.Text = t);
            Parcours.Noter("Composants réseau de Windows réinitialisés");
            return "Réparation complète effectuée. Redémarrez le PC pour la terminer.";
        });
    }

    private async void Veille_Click(object s, RoutedEventArgs e)
    {
        if (!Confirmer("Éviter les coupures", "Windows n'éteindra plus la carte réseau pour économiser l'énergie.\n\n" +
                "Conséquence : une connexion plus stable, et une autonomie légèrement réduite sur un ordinateur portable.\n\nCe changement est annulable depuis l'Historique.")) return;
        await AgirAsync("Modification en cours...", async () => await Task.Run(ReparationReseau.InterdireVeille) > 0
            ? "Windows n'éteindra plus la carte réseau."
            : "Rien à modifier : Windows n'éteint aucune carte réseau de ce PC.");
    }

    // ---------- DNS ----------

    private async void Dns_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button { DataContext: MesureDns { Option: var option } }) return;
        await AgirAsync($"Passage au DNS {option.Nom}...", async () =>
        {
            var carte = await Task.Run(Reseau.CarteUtilisee) ?? throw new InvalidOperationException("Aucun réseau connecté.");
            await Task.Run(() => ServeurDns.ChoisirAsync(carte, option));
            return $"DNS utilisé : {option.Nom}. L'ancien réglage peut être rétabli depuis l'Historique.";
        });
    }
}
