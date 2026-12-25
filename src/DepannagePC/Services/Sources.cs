namespace DepannagePC.Services;

/// <summary>Ce qui justifie un conseil. Adresse : page publique à consulter, ou null pour un avis issu de l'expérience.</summary>
public sealed record Source(string Nom, string Apport, string? Adresse = null);

/// <summary>
/// Sources des conseils, lues les 23 et 25/12/2026. Un logiciel n'est classé « À retirer » que si l'une d'elles, publique,
/// le concerne directement ; sinon, il est seulement « À vérifier ».
/// </summary>
public static class Sources
{
    public static readonly Source
        Experience = new("Expérience de dépannage", "Avis pratique, sans publication à l'appui. Il ne suffit jamais à classer un logiciel « À retirer »."),
        Microsoft = new("Microsoft, critères des logiciels indésirables", "Définit les comportements abusifs : affirmations trompeuses sur l'état du PC, logiciels ajoutés à une installation, désinstallation gênée.",
            "https://learn.microsoft.com/en-us/defender-xdr/criteria"),
        Defender = new("Microsoft, compatibilité de l'antivirus Defender", "Defender se désactive quand un autre antivirus est installé, et peut se réactiver quand celui-ci expire ou est retiré.",
            "https://learn.microsoft.com/en-us/defender-endpoint/microsoft-defender-antivirus-compatibility"),
        AdvancedSystemCare = new("Malwarebytes, Advanced SystemCare", "Classé « programme potentiellement indésirable » par cet éditeur d'antivirus.",
            "https://www.malwarebytes.com/blog/detections/pup-optional-advancedsystemcare"),
        DriverBooster = new("Malwarebytes, Driver Booster", "Classé « programme potentiellement indésirable » par cet éditeur d'antivirus.",
            "https://www.malwarebytes.com/blog/detections/pup-optional-iobitdriverbooster"),
        Wave = new("Malwarebytes, Wave Browser", "Classé « programme potentiellement indésirable » : il est aussi diffusé sans l'accord de l'utilisateur.",
            "https://www.malwarebytes.com/blog/detections/pup-optional-wave"),
        OneLaunch = new("Malwarebytes, OneLaunch", "Classé « programme potentiellement indésirable » : son installation modifie le navigateur sans accord.",
            "https://www.malwarebytes.com/blog/detections/pup-optional-onelaunch"),
        Ftc = new("FTC (États-Unis), Restoro et Reimage", "Leurs éditeurs ont accepté de payer 26 millions de dollars pour clore des accusations de fausses alertes, en mars 2024.",
            "https://www.ftc.gov/news-events/news/press-releases/2024/03/tech-support-firms-will-pay-26-million-settle-ftc-charges-they-deceived-consumers-buying-repair"),
        Flash = new("Adobe, fin de Flash Player", "Plus aucun correctif depuis le 31/12/2020. Adobe recommande de le désinstaller.", "https://www.adobe.com/products/flashplayer/end-of-life.html"),
        Silverlight = new("Microsoft, fin de Silverlight", "Prise en charge terminée le 12/10/2021.", "https://learn.microsoft.com/en-us/lifecycle/announcements/silverlight-end-of-support"),
        QuickTime = new("CISA (États-Unis), QuickTime pour Windows", "Plus aucun correctif d'Apple. L'agence recommande de le désinstaller.", "https://us-cert.cisa.gov/ncas/alerts/TA16-105A"),
        Skype = new("Microsoft, arrêt de Skype", "Service arrêté le 05/05/2025. Skype Entreprise n'est pas concerné.",
            "https://support.microsoft.com/en-us/skype/skype-is-retiring-in-may-2025-what-you-need-to-know-2a7d2501-427f-485e-8be0-2068a9f90472"),
        Java = new("Oracle, versions de Java prises en charge", "Java 6 et Java 7 ne figurent plus dans le calendrier, qui commence à Java 8.", "https://www.oracle.com/java/technologies/java-se-support-roadmap.html"),
        Arret41 = new("Microsoft, événement 41 (arrêt inattendu)", "Explique comment distinguer un écran bleu, un arrêt avec le bouton et une coupure sans trace.",
            "https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/event-id-41-restart"),
        EcranNoir = new("Microsoft, résoudre les écrans noirs", "Vérifications conseillées, dont le raccourci Windows + Ctrl + Maj + B, qui relance l'affichage.",
            "https://support.microsoft.com/en-us/windows/hardware/display-graphics/troubleshooting-blank-screens-in-windows"),
        CodesArret = new("Microsoft, codes d'incident", "Noms officiels des codes, y compris ceux des écrans noirs enregistrés sans arrêt de Windows.",
            "https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/kernel-live-dump-code-reference"),
        Rizin = new("Rizin, format des fichiers de plantage", "Projet libre qui décrit ce format, que Microsoft ne documente pas entièrement.", "https://github.com/rizinorg/rizin"),
        Win11Debloat = new("Win11Debloat", "Projet libre dont sont adaptés les réglages d'« Alléger Windows ». Le classement par profil est celui de DépannagePC.", "https://github.com/Raphire/Win11Debloat");

    /// <summary>Liste affichée dans « Méthode et limites ».</summary>
    public static readonly IReadOnlyList<Source> Toutes =
        [Microsoft, Defender, AdvancedSystemCare, DriverBooster, Wave, OneLaunch, Ftc, Flash, Silverlight, QuickTime, Skype, Java, Arret41, EcranNoir, CodesArret, Rizin, Win11Debloat, Experience];

    /// <summary>Réponse à « Pourquoi ce conseil ? ».</summary>
    internal static string Expliquer(ProgrammeInstalle p) =>
        $"{p.Nom} : {p.AvisTexte.ToLowerInvariant()}\n\n{p.Raison}\n\nSource : {p.Source.Nom}\n{p.Source.Apport}\n\n" +
        "Ce conseil vient du nom du logiciel : son fonctionnement sur ce PC n'a pas été analysé. La décision revient au propriétaire du PC.";
}
