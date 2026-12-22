# Journal des versions

Ce que chaque version de DépannagePC a apporté, de la plus récente à la plus ancienne.
L'exe se télécharge depuis l'onglet **Actions** du dépôt (voir « Télécharger et lancer » dans le [README](README.md)).

## v0.8.0 — Un parcours pour remettre un PC d'équerre
- **Remettre ce PC d'équerre** : l'appli s'ouvre sur un parcours en cinq étapes, dans l'ordre d'un vrai dépannage.
  Observer, retirer les programmes problématiques, alléger le démarrage, alléger Windows, redémarrer et constater.
  - Chaque étape explique quoi faire, et comment le dire simplement à la personne.
  - L'avancement est gardé après le redémarrage. Une étape peut être passée.
- **Avant et après** : mémoire, processus, processeur au repos, démarrage et place libre sont comparés après le redémarrage.
  L'appli prévient quand une partie du gain vient du redémarrage lui-même.
- **Logiciels installés** : signale les antivirus en trop, les faux accélérateurs et les logiciels abandonnés, avec la raison.
  - La désinstallation passe par **BCUninstaller**, gratuit et reconnu, téléchargé à la demande et vérifié. Il n'est pas installé sur le PC.
  - Une désinstallation ne s'annule pas : point de restauration avant, et liste des logiciels retirés dans l'Historique.
  - Après le retrait d'un antivirus, l'appli vérifie que celui de Windows a pris le relais.
- **Nettoyer les fichiers** : fichiers temporaires, vieux rapports d'erreur, copie mémoire d'un écran bleu, corbeille.
- **Démarrage** : les applis du Microsoft Store (Teams, Spotify, WhatsApp…) apparaissent enfin, et se désactivent comme les autres.
- **Corrigé**
  - « Réparer Windows » affichait « Terminé » même quand DISM avait échoué.
  - Si Windows ne donnait pas la liste des applis, l'écran Alléger faisait croire qu'il n'y avait rien à retirer.
  - Un nom de compte comme « Nero » pouvait fausser le conseil donné sur un programme au démarrage.
  - winget est lancé par son chemin complet : un faux winget posé à côté de l'appli ne peut plus être exécuté.

## v0.7.0 — Plus légère, plus fluide, plus stable
- **Exe plus petit** : environ 62 Mo au lieu de 74. Les parties de .NET que l'appli n'utilise jamais ont été retirées.
- **Passage à .NET 10** : la version précédente (.NET 8) ne reçoit plus de correctifs de sécurité de Microsoft depuis novembre 2026.
- **Plus fluide**
  - Les écrans Démarrage, Historique et Alléger Windows lisent leurs données en arrière-plan : la fenêtre ne se fige plus.
  - Le défilement des tableaux suit la molette sans sauter d'une ligne à l'autre.
  - Le diagnostic fait plusieurs vérifications à la fois.
  - Les capteurs ne sont plus lus quand la fenêtre est réduite ou quand on a changé d'écran.
- **Plus stable**
  - Une vérification qui ne répond pas ne bloque plus le diagnostic : elle est signalée au bout d'une minute.
  - L'appli ne s'ouvre plus en double, ce qui pouvait abîmer l'Historique : relancer l'exe affiche la fenêtre déjà ouverte.
  - Fermer pendant une réparation ou une optimisation demande confirmation.
  - Une réparation et une optimisation ne peuvent plus tourner en même temps.
  - Une erreur de capteur n'ouvre plus un message toutes les 2 secondes.

## v0.6.0 — Un diagnostic qui voit plus loin
- **Plantages des 30 derniers jours** : écrans bleus avec leur cause probable, erreurs matérielles, arrêts brutaux, programmes qui plantent souvent.
- **Pilotes** : périphériques en erreur ou sans pilote, avec le lien vers le site officiel du fabricant.
- **Santé des disques et de la batterie** : usure du SSD, heures de fonctionnement, erreurs de lecture, charge restante de la batterie.
- **Mauvais réglages laissés par d'autres optimiseurs** : horloge forcée, entretien de Windows coupé, TRIM désactivé, PC fixe bridé en économie d'énergie.
  - Bouton **Corriger** : remet le réglage normal de Windows, après confirmation, et s'annule depuis l'Historique.
- **Activité au repos** : signale un programme qui fait travailler le processeur alors que le PC ne fait rien.
- **Windows à jour ?** : version encore suivie par Microsoft ou non, date de la dernière mise à jour de sécurité.
- **Pare-feu** désactivé et **autres disques** presque pleins signalés.
- **Textes lisibles partout** : info-bulles, onglets, lignes sélectionnées et boutons survolés avaient un texte clair sur fond clair.
- **Moins de fausses alertes** : la température est mesurée plusieurs fois au repos, l'espace disque tient compte de la taille du disque,
  un périphérique secondaire sans pilote n'est plus présenté comme grave.
- **Plus honnête** : une vérification impossible est affichée au lieu d'être passée sous silence.
- **Antivirus** : un antivirus expiré ou pas à jour est maintenant signalé.
- L'avancement du diagnostic s'affiche étape par étape.

## v0.5.0 — Pilote des capteurs en un clic
- **Installation silencieuse de PawnIO** depuis l'écran Températures : aucune fenêtre à valider.
  - Passe par winget ; sans winget, télécharge l'installeur officiel 2.2.0 et vérifie son empreinte SHA-256 avant de le lancer.
  - Téléchargement dans le dossier réservé aux administrateurs, fichier verrouillé pendant l'exécution.
- Noté dans l'**Historique** : Annuler désinstalle PawnIO en silence.
- Le **Diagnostic** propose « Installer » quand la température du processeur est illisible.

## v0.4.0 — Revue de sécurité et de fiabilité
- **Sécurité** : `%ProgramData%\DepannagePC` réservé aux administrateurs ; l'annulation n'exécute que des opérations connues ;
  paramètres PowerShell passés sans risque d'injection.
- **Bon compte** : les réglages utilisateur visent la session ouverte, même si l'appli est élevée avec un autre compte admin.
- **Réversibilité** : clés créées supprimées à l'annulation, conflits signalés si une valeur a changé depuis,
  historique corrompu mis de côté sans écrasement, annulation de groupe qui continue après une erreur.
- **Catalogue** affiné : télémétrie découpée en trois réglages, plusieurs applis reclassées, réglages risqués retirés ou déplacés.
- **Tests automatiques** (xUnit) et CI durcie (actions épinglées, empreinte de l'exe, Dependabot).

## v0.3.0 — Optimisation par profils, tout expliqué
- Écran **Alléger et optimiser** : 4 profils cumulatifs.
  - **Minimum** : base saine, sans le surplus de Windows.
  - **Recommandé** : rapide, fiable et serein pour travailler ou jouer.
  - **Agressif** : joueurs et PC modestes, performances avant le confort visuel.
  - **Total** : poste de calcul, le moins de parasites possible.
- 40 réglages et une centaine d'applis préinstallées, chacun expliqué : « ce que ça fait », « ce que ça change pour toi ».
- Catalogue adapté de [Win11Debloat](https://github.com/Raphire/Win11Debloat) (licence MIT) ; l'antivirus n'est jamais affaibli.
- Point de restauration avant toute optimisation.
- Cartes de profils détaillées, info-bulles sur chaque bouton, rubrique « Comprendre chaque bouton » sur la réparation.

## v0.2.0 — Réversible et diagnostic
- **Historique** persistant (survit au redémarrage) avec Annuler et Tout annuler.
- **Diagnostic** en lecture seule : disques, antivirus, redémarrage en attente, durée d'allumage, démarrage,
  fichiers temporaires, points de restauration, température, mémoire.
- **Démarrage** : conseil par programme ; sécurité, son, pilotes, clavier et souris protégés ;
  bouton « désactiver tous les sans souci ».

## v0.1.0 — Première version
- Application WPF .NET 8, exe unique portable, droits administrateur.
- **Températures et capteurs** (LibreHardwareMonitor).
- **Réparer Windows** : DISM CheckHealth / ScanHealth / RestoreHealth, SFC, nettoyage WinSxS, « Tout réparer ».
- **Programmes au démarrage** : activer ou désactiver, comme le Gestionnaire des tâches.
- **Point de restauration** en un clic et **journal** des actions.
- Compilation automatique sur Windows par GitHub Actions.

## Prévu
- Service ventilateurs en arrière-plan (courbes, sécurité température, retour au BIOS si arrêt).
- v0.9, après le redémarrage : mises à jour de Windows et des logiciels, réparation de Windows Update et de Defender,
  pilotes manquants avec Snappy Driver Installer Origin, réinstallation propre et bilan pour la personne.
- Réparations réseau, nettoyage du registre avec sauvegarde.
- Signature de l'exe.
