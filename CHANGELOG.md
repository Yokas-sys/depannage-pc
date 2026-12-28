# Journal des versions

Nouveautés et corrections de chaque version de DépannagePC, de la plus récente à la plus ancienne.
L'exe se télécharge depuis l'onglet **Actions** du dépôt (voir « Télécharger et lancer » dans le [README](README.md)).

## v0.9.6 — Arrêts et plantages expliqués
- **Arrêts et plantages** : nouvel écran, accessible depuis le menu et depuis le bouton « Explorer » du diagnostic.
  - Chaque arrêt anormal est classé : écran bleu, PC éteint en maintenant le bouton, arrêt pendant la mise en veille, ou coupure sans aucune trace.
  - Les écrans noirs sont recherchés même si Windows ne s'est pas arrêté : la carte graphique qui cesse de répondre laisse des traces séparées.
  - Les fichiers de plantage sont lus directement par l'application, qui affiche le pilote en cause, son éditeur et sa version.
  - Les erreurs des dix minutes précédant l'arrêt sont affichées : carte graphique, disque, température, matériel.
  - « Causes à vérifier » résume les indices et propose les vérifications à faire, de la mieux étayée à la plus générale.
  - Tous les détails peuvent être copiés ou enregistrés dans une page à transmettre. Rien n'est envoyé en ligne.
- **Diagnostic** : la carte des arrêts brutaux indique leur répartition, et une nouvelle carte signale une carte graphique qui cesse de répondre.
  Si Windows n'enregistre pas les plantages, une correction annulable est proposée.

## v0.9.5 — Clarté du parcours et des conseils
- **Parcours plus lisible** : seule l'étape en cours est ouverte, avec un seul bouton principal. Les étapes faites affichent leur résultat.
  - Les outils d'une même étape s'enchaînent : une étape n'est faite qu'après tous ses outils, ce qui évite d'oublier le nettoyage ou les pilotes.
  - La phrase à expliquer à l'utilisateur reste visible pendant l'utilisation de l'outil.
  - Pendant l'étape 1, le diagnostic annonce les actions prévues plus tard au lieu de les proposer tout de suite.
  - Un second redémarrage est proposé après les mises à jour, si Windows le demande.
- **Menu** : les outils sont rangés par thème.
- **Configuration du PC** : l'application indique avant l'essai ce qui n'est pas disponible, et pourquoi (réglage des ventilateurs sur un ordinateur portable, test de refroidissement). Le diagnostic précise les vérifications non prévues pour le PC.
- **Avis d'un technicien** : un avertissement apparaît quand les signes relevés dépassent ce qu'un logiciel peut réparer. Il n'empêche aucune action.
- **Méthode et limites** : nouvel écran avec les critères des conseils, leurs sources, ce qui peut être annulé et ce qui ne le peut pas.
- **Logiciels installés** : « Pourquoi ce conseil ? » indique la source de chaque avis. Sans source publique, un logiciel est désormais « À vérifier » et non « À retirer ».
- **Alléger Windows** : les profils se lisent sans défilement. **Programmes au démarrage** : les détails techniques sont masqués par défaut.

## v0.9.4 — Conseils, installation en lot et rapport
- **Installer des logiciels** : seize logiciels courants et gratuits, à cocher et à installer à la suite. Annuler une installation depuis l'Historique désinstalle le logiciel.
- **Test de refroidissement** (écran Températures) : le processeur travaille au maximum pendant 3 minutes. L'application contrôle sa température, sa vitesse et l'exactitude de ses calculs.
  Le test s'arrête automatiquement si la température est trop élevée, et à tout moment sur demande.
- **Diagnostic**
  - Signale une mémoire vive qui fonctionne sous la vitesse prévue, et un écran qui n'utilise pas sa fluidité maximale.
  - Indique la durée du dernier démarrage et ce qui l'a ralenti.
  - Nouveau niveau « Conseil », en bleu : rien d'anormal, mais une amélioration est possible.
  - Bouton **Enregistrer le rapport** : résultats et liste du matériel dans une page à imprimer ou à transmettre. Rien n'est envoyé en ligne.
- **Affichage** : barres de défilement plus discrètes et menu plus compact.

## v0.9.3 — Ventilateurs
- **Ventilateurs** : la vitesse suit la température, avec trois profils (silencieux, équilibré, performance) ou une courbe personnalisée pour chaque ventilateur.
  - Un service Windows applique les réglages en permanence, même lorsque l'application est fermée. Il se retire depuis l'écran ou depuis l'Historique.
  - Sécurités : pleine vitesse à partir de 90 °C, aucune courbe sous 30 %, retour à la gestion d'origine si une température devient illisible, relance d'un ventilateur arrêté.
  - Les pompes de refroidissement liquide reconnues et le ventilateur de la carte graphique ne sont pas modifiés.
  - La plupart des ordinateurs portables ne permettent pas ce réglage : l'application l'indique.

## v0.9.2 — Registre
- **Nettoyer le registre** : retire uniquement les traces de logiciels qui ne sont plus sur le PC. En cas de doute, l'entrée est conservée.
  Chaque retrait est sauvegardé et annulable. Ce nettoyage supprime des erreurs au démarrage, mais n'accélère pas le PC.

## v0.9.1 — Réseau et Internet
- **Vérification de la connexion** : indique si la coupure vient du PC, de la box, d'Internet ou du DNS, et signale les réglages anormaux (proxy inactif, fichier hosts modifié, réception limitée).
- **Réparations** : une réparation simple, sans conséquence, puis une réparation complète pour les pannes qui persistent.
- **Éviter les coupures du Wi-Fi** : empêche Windows d'éteindre la carte réseau pour économiser l'énergie.
- **Choix du DNS** : l'application mesure les principaux services et conseille le plus rapide seulement si l'écart est notable. Si le nouveau DNS ne répond pas, l'ancien est rétabli aussitôt.

## v0.9.0 — Après le redémarrage
Le parcours passe de cinq à huit étapes : mettre à jour et réparer, réinstaller les logiciels endommagés, vérifier et conclure.
- **Mises à jour** : celles de Windows et des logiciels installés sont réunies dans une seule liste, installées une par une et avec leur résultat.
  - Les mises à jour facultatives et les changements de version majeure d'un logiciel ne sont pas cochés d'office.
  - Un point de restauration est créé au préalable. L'installation peut être arrêtée entre deux mises à jour.
- **Réparer Windows Update** : réactive les services désactivés, retire les blocages, remet à zéro les dossiers de travail, puis vérifie qu'une recherche fonctionne.
- **Réparer Defender** : réactive l'antivirus de Windows et télécharge de nouveau ses définitions de virus. Sans effet si un autre antivirus est actif.
- **Pilotes** : liste uniquement les périphériques en erreur. Le pilote est cherché dans Windows Update, puis avec **Snappy Driver Installer Origin**, puis sur le site du fabricant.
- **Réinstallation propre** : un logiciel endommagé est désinstallé complètement avec BCUninstaller, puis réinstallé dans sa dernière version.
  La liste des logiciels à réinstaller est conservée après un redémarrage.
- **Bilan de l'intervention** : problème de départ, résultat, comparaison avant et après, actions effectuées et points à surveiller, dans une page à imprimer ou à transmettre. Rien n'est envoyé en ligne.
- **Parcours** : une étape terminée se réduit à une ligne, et les boutons de redémarrage et de comparaison se trouvent dans leur étape.

## v0.8.0 — Parcours de remise en état
- **Remise en état du PC** : l'application s'ouvre sur un parcours en cinq étapes, dans l'ordre d'une intervention de dépannage.
  Observer, retirer les programmes problématiques, alléger le démarrage, alléger Windows, redémarrer et comparer.
  - Chaque étape précise les actions à effectuer et propose une explication simple pour l'utilisateur.
  - L'avancement est conservé après le redémarrage. Chaque étape est facultative.
- **Avant et après** : mémoire, processus, processeur au repos, démarrage et espace libre sont comparés après le redémarrage.
  L'application prévient quand une partie du gain vient du redémarrage lui-même.
- **Logiciels installés** : signale les antivirus superflus, les logiciels d'optimisation douteux et les logiciels abandonnés, avec la raison.
  - La désinstallation s'effectue avec **BCUninstaller**, gratuit et reconnu, téléchargé à la demande et vérifié. Il n'est pas installé sur le PC.
  - Une désinstallation n'est pas annulable : un point de restauration est créé au préalable, et la liste des logiciels retirés est conservée dans l'Historique.
  - Après le retrait d'un antivirus, l'application vérifie que celui de Windows a pris le relais.
- **Nettoyer les fichiers** : fichiers temporaires, anciens rapports d'erreur, copie mémoire d'un écran bleu, corbeille.
- **Démarrage** : les applications du Microsoft Store (Teams, Spotify, WhatsApp…) sont désormais affichées et se désactivent comme les autres.
- **Textes** : tous les écrans et la documentation ont été réécrits dans un style simple et professionnel.
- **Corrigé**
  - « Réparer Windows » affichait « Terminé » même quand DISM avait échoué.
  - Si Windows ne donnait pas la liste des applications, l'écran Alléger Windows indiquait à tort qu'aucun élément n'était à retirer.
  - Un nom de compte comme « Nero » pouvait fausser le conseil donné sur un programme au démarrage.
  - winget est lancé par son chemin complet : un faux winget placé à côté de l'application ne peut plus être exécuté.

## v0.7.0 — Plus légère, plus fluide, plus stable
- **Exe plus petit** : environ 62 Mo au lieu de 74. Les parties de .NET que l'application n'utilise jamais ont été retirées.
- **Passage à .NET 10** : la version précédente (.NET 8) ne reçoit plus de correctifs de sécurité de Microsoft depuis novembre 2026.
- **Plus fluide**
  - Les écrans Démarrage, Historique et Alléger Windows lisent leurs données en arrière-plan : la fenêtre ne se fige plus.
  - Le défilement des tableaux suit la molette sans sauter d'une ligne à l'autre.
  - Le diagnostic fait plusieurs vérifications à la fois.
  - Les capteurs ne sont plus lus quand la fenêtre est réduite ou quand on a changé d'écran.
- **Plus stable**
  - Une vérification qui ne répond pas ne bloque plus le diagnostic : elle est signalée au bout d'une minute.
  - L'application ne s'ouvre plus en double, ce qui pouvait abîmer l'Historique : relancer l'exe affiche la fenêtre déjà ouverte.
  - Fermer pendant une réparation ou une optimisation demande confirmation.
  - Une réparation et une optimisation ne peuvent plus tourner en même temps.
  - Une erreur de capteur n'ouvre plus un message toutes les 2 secondes.

## v0.6.0 — Diagnostic approfondi
- **Plantages des 30 derniers jours** : écrans bleus avec leur cause probable, erreurs matérielles, arrêts brutaux, programmes qui plantent souvent.
- **Pilotes** : périphériques en erreur ou sans pilote, avec le lien vers le site officiel du fabricant.
- **Santé des disques et de la batterie** : usure du SSD, heures de fonctionnement, erreurs de lecture, charge restante de la batterie.
- **Réglages incorrects laissés par d'autres logiciels d'optimisation** : horloge forcée, entretien de Windows désactivé, TRIM désactivé, PC fixe limité par le mode économie d'énergie.
  - Bouton **Corriger** : remet le réglage normal de Windows, après confirmation, annulable depuis l'Historique.
- **Activité au repos** : signale un programme qui sollicite le processeur alors que le PC est au repos.
- **Mises à jour de Windows** : prise en charge de la version par Microsoft, date de la dernière mise à jour de sécurité.
- **Pare-feu** désactivé et **autres disques** presque pleins signalés.
- **Textes lisibles partout** : info-bulles, onglets, lignes sélectionnées et boutons survolés avaient un texte clair sur fond clair.
- **Moins de fausses alertes** : la température est mesurée plusieurs fois au repos, l'espace disque tient compte de la taille du disque,
  un périphérique secondaire sans pilote n'est plus présenté comme grave.
- **Transparence** : une vérification impossible est signalée.
- **Antivirus** : un antivirus expiré ou non mis à jour est maintenant signalé.
- L'avancement du diagnostic s'affiche étape par étape.

## v0.5.0 — Installation simplifiée du pilote des capteurs
- **Installation automatique de PawnIO** depuis l'écran Températures : aucune fenêtre à valider.
  - Passe par winget ; sans winget, télécharge l'installeur officiel 2.2.0 et vérifie son empreinte SHA-256 avant de le lancer.
  - Téléchargement dans le dossier réservé aux administrateurs, fichier verrouillé pendant l'exécution.
- Noté dans l'**Historique** : Annuler désinstalle PawnIO en silence.
- Le **Diagnostic** propose « Installer » quand la température du processeur est illisible.

## v0.4.0 — Revue de sécurité et de fiabilité
- **Sécurité** : `%ProgramData%\DepannagePC` réservé aux administrateurs ; l'annulation n'exécute que des opérations connues ;
  paramètres PowerShell passés sans risque d'injection.
- **Bon compte** : les réglages utilisateur visent la session ouverte, même si l'application est élevée avec un autre compte admin.
- **Réversibilité** : clés créées supprimées à l'annulation, conflits signalés si une valeur a changé depuis,
  historique corrompu mis de côté sans écrasement, annulation de groupe qui continue après une erreur.
- **Catalogue** affiné : télémétrie découpée en trois réglages, plusieurs applications reclassées, réglages risqués retirés ou déplacés.
- **Tests automatiques** (xUnit) et CI durcie (actions épinglées, empreinte de l'exe, Dependabot).

## v0.3.0 — Optimisation par profils
- Écran **Alléger et optimiser** : 4 profils cumulatifs.
  - **Minimum** : base saine, sans les éléments superflus de Windows.
  - **Recommandé** : rapide et fiable pour travailler ou jouer.
  - **Agressif** : joueurs et PC modestes, performances avant le confort visuel.
  - **Total** : poste de calcul, le minimum de programmes en arrière-plan.
- 40 réglages et une centaine d'applications préinstallées, avec une explication pour chacun.
- Catalogue adapté de [Win11Debloat](https://github.com/Raphire/Win11Debloat) (licence MIT) ; l'antivirus n'est jamais affaibli.
- Point de restauration avant toute optimisation.
- Cartes de profils détaillées, info-bulles sur chaque bouton, rubrique « Comprendre chaque bouton » sur la réparation.

## v0.2.0 — Réversible et diagnostic
- **Historique** persistant (survit au redémarrage) avec Annuler et Tout annuler.
- **Diagnostic** en lecture seule : disques, antivirus, redémarrage en attente, durée d'allumage, démarrage,
  fichiers temporaires, points de restauration, température, mémoire.
- **Démarrage** : conseil par programme ; sécurité, son, pilotes, clavier et souris protégés ;
  bouton de désactivation des programmes non essentiels.

## v0.1.0 — Première version
- Application WPF .NET 8, exe unique portable, droits administrateur.
- **Températures et capteurs** (LibreHardwareMonitor).
- **Réparer Windows** : DISM CheckHealth / ScanHealth / RestoreHealth, SFC, nettoyage WinSxS, « Tout réparer ».
- **Programmes au démarrage** : activer ou désactiver, comme le Gestionnaire des tâches.
- **Point de restauration** en un clic et **journal** des actions.
- Compilation automatique sur Windows par GitHub Actions.

## Prévu
- Version 1.0 après les essais sur plusieurs PC réels.
- Signature de l'exe.
