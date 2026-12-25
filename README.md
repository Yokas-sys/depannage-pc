# DépannagePC

**Diagnostic, réparation et optimisation de PC Windows, en toute sécurité.**

DépannagePC réunit dans une seule application les outils nécessaires pour vérifier, réparer et alléger un PC
sous Windows 10 ou 11. Chaque action est expliquée avant d'être lancée, et les réglages modifiés peuvent être annulés.
Les suppressions (logiciels, fichiers inutiles) sont définitives : l'application le signale et demande une confirmation.

> Aucune connaissance technique n'est nécessaire : l'application indique en français clair ce qui fonctionne, ce qui pose problème et la solution conseillée.

---

## Le parcours de remise en état

L'application s'ouvre sur huit étapes, dans l'ordre d'une intervention de dépannage :

1. **Observer** : le PC est mesuré au repos, puis le diagnostic vérifie son état général.
2. **Retirer les programmes problématiques** : antivirus non payé, logiciels abandonnés ou signalés comme indésirables.
3. **Alléger le démarrage** : moins de programmes lancés, donc un PC disponible plus rapidement.
4. **Alléger Windows** et supprimer les fichiers inutiles.
5. **Redémarrer et comparer** : à sa réouverture, l'application compare le PC avant et après.
6. **Mettre à jour et réparer** : Windows, les logiciels et les pilotes manquants.
7. **Réinstaller les logiciels endommagés**, après les avoir complètement retirés.
8. **Vérifier et conclure** : le problème de départ est contrôlé avec l'utilisateur, puis un bilan est créé.

Les outils d'une même étape s'enchaînent, et la phrase à expliquer à l'utilisateur reste affichée. Chaque étape est facultative,
et tous les outils restent accessibles directement depuis le menu.

## Les outils

| Écran | Utilité | Modifie le PC ? |
| --- | --- | --- |
| **Diagnostic** | Vérifie le PC en une vingtaine de secondes : mises à jour de Windows, disques, batterie, pilotes, plantages récents, antivirus, pare-feu, températures, mémoire, réglages modifiés par d'autres logiciels, durée du démarrage, matériel sous ses capacités. Un rapport peut être enregistré. | Non. Si un réglage est incorrect, un bouton « Corriger » propose de le rétablir. Cette correction est annulable. |
| **Arrêts et plantages** | Explique chaque arrêt anormal et chaque écran noir des 30 derniers jours : cause probable, pilote en cause, erreurs relevées juste avant et vérifications à faire. Un rapport peut être enregistré. | Non. |
| **Logiciels installés** | Signale les logiciels à retirer ou à vérifier, avec la raison et la source de chaque avis. La désinstallation s'effectue dans BCUninstaller, téléchargé à la demande. Un logiciel endommagé peut être retiré puis réinstallé. | Oui, en cas de désinstallation. **Cette action n'est pas annulable** : l'Historique conserve uniquement la liste. |
| **Mises à jour** | Réunit les mises à jour de Windows et des logiciels. Chacune affiche son résultat. | Oui. **Cette action n'est pas annulable depuis l'Historique** : un point de restauration est créé au préalable. |
| **Nettoyer les fichiers** | Supprime les fichiers temporaires, les anciens rapports d'erreur et, sur demande, le contenu de la corbeille. | Oui. **La suppression est définitive.** Vos documents ne sont pas concernés. |
| **Nettoyer le registre** | Retire les traces de logiciels qui ne sont plus sur le PC. | Oui, et c'est annulable. |
| **Réseau et Internet** | Indique d'où vient une panne de connexion, propose des réparations et compare les services DNS. | Oui, après votre accord. Les réglages sont annulables, sauf la réparation complète, précédée d'un point de restauration. |
| **Ventilateurs** | Adapte la vitesse des ventilateurs à la température, selon un profil ou une courbe personnalisée. | Oui, et c'est annulable. Un service Windows est installé pour appliquer les réglages en permanence. |
| **Températures et capteurs** | Affiche la température du processeur, de la carte graphique et des disques, ainsi que la vitesse des ventilateurs. Un test de 3 minutes contrôle le refroidissement. | Non. Si nécessaire, un bouton propose d'installer le pilote de lecture des capteurs. |
| **Réparer Windows** | Répare les fichiers endommagés de Windows avec les outils officiels de Microsoft (DISM et SFC). Le bouton « Tout réparer » effectue les étapes dans le bon ordre. Deux autres boutons réparent Windows Update et l'antivirus Defender. | Oui, uniquement pour rétablir l'état d'origine. Vos documents et vos programmes ne sont pas modifiés. |
| **Pilotes** | Liste les périphériques en erreur et cherche leur pilote dans Windows Update, puis avec Snappy Driver Installer, puis sur le site du fabricant. | Oui, après votre accord et un point de restauration. Un pilote qui fonctionne n'est jamais remplacé d'office. |
| **Bilan de l'intervention** | Résume le problème, le résultat, les actions et les points à surveiller dans une page à imprimer ou à transmettre. | Non. Le fichier est enregistré à l'emplacement choisi et n'est jamais envoyé en ligne. |
| **Installer des logiciels** | Installe à la suite des logiciels courants et gratuits, choisis dans une liste. | Oui. Annuler une installation désinstalle le logiciel. |
| **Programmes au démarrage** | Empêche les programmes non essentiels de se lancer à l'allumage, pour un démarrage plus rapide. | Oui, et c'est annulable. Aucun programme n'est désinstallé. |
| **Alléger Windows** | Retire les publicités et les applications superflues, et optimise les réglages de Windows selon un profil au choix. | Oui, et c'est annulable. |
| **Méthode et limites** | Présente les critères des conseils, leurs sources et ce que l'application ne peut pas garantir. | Non. |
| **Historique** | Liste tous les changements effectués par l'application, avec la possibilité de les annuler un par un ou tous à la fois. | Il permet de revenir à l'état d'origine. |

## Les 4 profils d'optimisation

Le profil sélectionné coche les réglages correspondants, tous expliqués. Vous pouvez ensuite décocher les éléments à conserver.

| Profil | Public | Résultat |
| --- | --- | --- |
| **Minimum** | Tous les utilisateurs, en particulier sur un PC neuf. | Moins de publicités et un menu Démarrer simplifié. Aucune fonction utile n'est retirée. |
| **Recommandé** | Usage courant, professionnel ou jeu. | Un PC plus rapide et plus fiable. Choix conseillé en cas d'hésitation. |
| **Agressif** | Joueurs et PC modestes. | Une interface plus sobre et quelques applications secondaires en moins, pour de meilleures performances. |
| **Total** | Poste dédié au calcul ou à la recherche. | Certaines fonctions ne sont plus disponibles (localisation, chiffrement automatique…). Réservé aux utilisateurs avancés. |

Chaque profil inclut le précédent : Recommandé applique tous les réglages de Minimum, et ainsi de suite.

## Garanties

- **Transparence** : la fonction et les conséquences de chaque réglage sont affichées.
- **Réglages annulables** : chaque changement est enregistré dans l'Historique, conservé après un redémarrage.
- **Point de restauration** : il est créé avant chaque optimisation, désinstallation, mise à jour ou installation de pilote.
- **Aucune suppression sans accord** : une désinstallation ou un nettoyage demande toujours une confirmation. Les programmes au démarrage sont désactivés, pas désinstallés, et les applications retirées peuvent être réinstallées.
- **Éléments essentiels protégés** : antivirus, son, pilotes, clavier et souris ne peuvent pas être désactivés.
- **Conseils justifiés** : un logiciel n'est classé « À retirer » que si une source publique le concerne. Le propriétaire du PC décide.
- **Limites annoncées** : l'application indique ce que le PC ne permet pas, et conseille un technicien si le matériel semble en cause.

Les réparations ne sont pas annulables, car elles rétablissent l'état d'origine de Windows : fichiers système (SFC et DISM), Windows Update et Defender.
Seuls les réglages corrigés par la réparation de Windows Update peuvent être annulés. Le nettoyage des anciennes versions de fichiers de Windows est également définitif.

## Télécharger et lancer

1. Ouvrez l'onglet **[Actions](https://github.com/Yokas-sys/depannage-pc/actions/workflows/build.yml)** du dépôt, puis la dernière exécution réussie de « Compilation Windows ».
2. En bas de la page, téléchargez **DepannagePC-win-x64** et décompressez le fichier.
3. Lancez **DepannagePC.exe**. Windows demande l'autorisation administrateur, nécessaire pour réparer et régler le système.
4. Cliquez sur **Commencer** et suivez les étapes.

L'application est portable : elle ne nécessite aucune installation et fonctionne depuis une clé USB. Seul le réglage des ventilateurs, s'il est utilisé, installe un service sur le PC. Elle n'est pas encore signée :
Windows peut afficher « Windows a protégé votre ordinateur ». Dans ce cas, cliquez sur **Informations complémentaires**, puis sur **Exécuter quand même**.

## Évolution du projet

Le contenu de chaque version est détaillé dans le **[journal des versions](CHANGELOG.md)**.

La version 1.0 suivra les essais sur plusieurs PC réels.

---

## Pour les développeurs

Application WPF .NET 10, exe unique autonome, droits administrateur (`app.manifest`).

- **Historique** : `%ProgramData%\DepannagePC\historique.json`, dossier réservé aux administrateurs.
  L'annulation n'exécute que des opérations connues de l'application, vérifie qu'une valeur n'a pas changé depuis,
  et supprime les clés qu'un réglage a créées. Les réglages utilisateur visent la session ouverte.
- **Parcours** : `Services/Parcours.cs` décrit les étapes ; l'avancement est dans `parcours.json`, même dossier.
  Conception : `docs/superpowers/specs/`, un document pour les étapes 1 à 5, un pour les étapes 6 à 8 et un pour les versions 0.9.1 à 0.9.4.
- **Outils externes** : versions portables épinglées par empreinte SHA-256 dans `Services/OutilPortable.cs`, effacées à la fin du parcours.
  [BCUninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) (Apache 2.0) et
  [Snappy Driver Installer Origin](https://www.glenn.delahoy.com/snappy-driver-installer-origin/) (GPLv3).
- **Mises à jour** : Windows Update Agent (COM) dans `Services/MisesAJourWindows.cs`, winget dans `Services/Winget.cs`.
- **Ventilateurs** : `Services/ServiceVentilateurs.cs` (le même exe, lancé avec `--service-ventilateurs`) et `Services/Regulateur.cs`, testé sans matériel.
  Le service, ses réglages et son journal sont dans `%ProgramFiles%\DepannagePC.Ventilateurs`. Conception et sécurités : `docs/superpowers/specs/`.
- **Nettoyage** : `Services/FichiersProteges.cs` contrôle l'emplacement réel de chaque fichier avant de le supprimer.
- **Capteurs** : [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), pilote
  [PawnIO](https://github.com/namazso/PawnIO) installé par winget ou par l'installeur officiel vérifié par empreinte.
- **Catalogue d'optimisation** : `src/DepannagePC/Donnees/Debloat.json`, adapté de
  [Win11Debloat](https://github.com/Raphire/Win11Debloat) (licence MIT, voir `src/DepannagePC/Donnees/LICENSE-Win11Debloat.txt`),
  régénéré par `outils/` (voir `outils/LISEZMOI.md`).

### Tests
```
dotnet test tests/DepannagePC.Tests
```
Sous Windows uniquement (registre réel, dans `HKCU\Software\DepannagePC.Tests`).

### Compiler
```
dotnet publish src/DepannagePC/DepannagePC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
