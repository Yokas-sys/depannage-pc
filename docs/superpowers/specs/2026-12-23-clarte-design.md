# Version 0.9.5 : clarté du parcours et des conseils

Objectif : après un essai complet par Yokas, rendre le parcours plus lisible, dire ce que le PC ne permet pas, justifier les conseils
et orienter vers un technicien quand un logiciel ne suffit pas.

## Parcours
- Les huit étapes et leur ordre ne changent pas. Une seule est ouverte ; les autres se réduisent à leur titre et à leur résultat.
- `SuiviParcours.OutilsFaits` retient les outils utilisés. `Parcours.TerminerOutil` ne marque l'étape faite qu'après le dernier.
- `MainWindow.Avancer` ouvre l'outil suivant, puis l'étape suivante. Il revient au parcours pour les redémarrages et à la fin.
- `Parcours.Reporter` : pendant une étape, une action qui relève d'une étape suivante est annoncée, pas proposée.
- `Parcours.Resumer` n'affiche que ce qui est encore en place dans l'Historique.

## Configuration du PC
- `ConfigurationPc` lit le type de boîtier. En cas de doute, aucune fonction n'est déconseillée.
- Le réglage des ventilateurs n'est jamais bloqué sur un ordinateur portable, car quelques modèles le permettent.

## Avis d'un technicien
- Chaque vérification du diagnostic décide si son résultat dépasse ce qu'un logiciel peut réparer (`ResultatDiagnostic.Technicien`).
- L'avertissement est seulement affiché : écran Diagnostic, parcours, bilan et rapport. Il ne modifie et ne bloque rien.

## Sources
- « À retirer » exige une source publique qui vise le logiciel ; un test le contrôle. Sinon : « À vérifier ».
- Pages lues le 23/12/2026. À relire avant chaque version majeure, car une page peut changer d'adresse.

## Approches écartées
- Un assistant plein écran, une étape par page : plus guidé, mais il masque l'ensemble et complique le retour en arrière.
- Bloquer les étapes suivantes en cas de disque défaillant : le propriétaire du PC doit rester libre de continuer.
