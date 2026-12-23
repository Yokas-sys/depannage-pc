# v0.9 : après le redémarrage

Suite du [parcours](2026-12-22-parcours-design.md). Trois étapes s'ajoutent après « Redémarrer et comparer ».

| Étape | Écrans | Outils |
| --- | --- | --- |
| 6. Mettre à jour et réparer | Mises à jour, Réparer Windows, Pilotes | Windows Update (API COM), winget, DISM, SFC, Defender, Snappy |
| 7. Réinstaller proprement | Logiciels installés | BCUninstaller, winget |
| 8. Vérifier et conclure | Bilan de l'intervention | aucun (page HTML autonome) |

Chaque écran est livré séparément, après un contrôle du code puis des fonctions et de l'ergonomie.

## Règles
- Un réglage modifié passe par l'Historique et s'annule. Trois exceptions, annoncées avant l'action : les mises à jour,
  les réparations et la levée d'un blocage de Defender (l'annuler désactiverait la protection du PC).
- Un point de restauration précède les mises à jour, les pilotes et les désinstallations.
- PC géré par une organisation : ses stratégies ne sont pas modifiées.
- Les actions faites pendant le parcours sont notées (`Parcours.Noter`) pour alimenter le bilan.

## Mises à jour
- Windows : `Microsoft.Update.Session`, recherche `Type='Software'`. Installation une par une, pour afficher l'avancement et
  pouvoir s'arrêter entre deux. Les mises à jour facultatives ne sont pas cochées. Le passage à une nouvelle version de Windows
  reste dans Windows Update.
- Logiciels : `winget upgrade`. winget n'a pas de sortie structurée : le tableau est lu d'après la position des colonnes de
  l'en-tête, qui ne dépend pas de la langue.

## Réparer Windows Update
1. Services désactivés par un « optimiseur » remis à leur démarrage normal (annulable).
2. Stratégies qui bloquent les mises à jour retirées (annulable), sauf sur un PC géré.
3. Services arrêtés ; `SoftwareDistribution\DataStore`, `SoftwareDistribution\Download` et `catroot2` renommés, comme le
   prévoit la procédure de Microsoft ; services relancés dans tous les cas.
4. Une vraie recherche vérifie le résultat. Les anciens dossiers ne sont effacés que si elle réussit.

Écartés, car sans effet utile sur Windows 10 et 11 ou risqués : `regsvr32` en série, `sc sdset`, `netsh winsock reset`.

## Réparer Defender
Refusé si un autre antivirus est actif. Stratégies de blocage retirées, `MpCmdRun -WdEnable`, définitions retéléchargées, puis état relu.

## Pilotes
Seuls les périphériques que Windows signale en erreur sont traités. Ordre : Windows Update, Snappy Driver Installer Origin s'il en
reste, site du fabricant. Un pilote qui fonctionne n'est jamais remplacé d'office : c'est la première cause de panne de ces outils.
Le site de Snappy refuse parfois les téléchargements automatiques : l'application n'insiste pas et propose d'ouvrir la page officielle.

## Réinstaller proprement
Identifiant winget trouvé d'abord, désinstallation avec BCUninstaller, puis réinstallation. La liste « à réinstaller » est
enregistrée avec le parcours : elle survit à un redémarrage demandé par le désinstalleur.

## Bilan
Problème de départ, résultat constaté, avant et après, actions, points à surveiller. Page HTML autonome, imprimable, enregistrée où
l'utilisateur le choisit. Tout texte saisi ou lu sur le PC est encodé. Rien n'est envoyé en ligne.
