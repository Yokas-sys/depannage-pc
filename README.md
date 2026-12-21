# DépannagePC

**Remettre un PC Windows d'équerre, simplement et sans risque.**

DépannagePC regroupe dans une seule appli ce qu'il faut pour vérifier, réparer et alléger un PC
sous Windows 10 ou 11. Chaque bouton explique ce qu'il fait avant que tu cliques, et tout ce que
l'appli change peut être annulé.

> Pas besoin d'être informaticien : l'appli te dit en français clair ce qui va bien, ce qui ne va pas, et quoi faire.

---

## Ce que l'appli fait pour toi

| Écran | À quoi ça sert | Est-ce que ça modifie le PC ? |
| --- | --- | --- |
| **Diagnostic** | Fait le tour du PC en une vingtaine de secondes : mises à jour de Windows, disques, batterie, pilotes, plantages récents, antivirus, pare-feu, températures, mémoire, réglages abîmés par d'autres logiciels… et dit ce qui va bien ou pas. | Non, il ne fait que regarder. Si un réglage est mauvais, un bouton « Corriger » te propose de le remettre à la normale, et c'est annulable. |
| **Températures et capteurs** | Affiche la chaleur du processeur, de la carte graphique, des disques et la vitesse des ventilateurs. | Non. Un bouton propose d'installer le petit pilote nécessaire si besoin. |
| **Réparer Windows** | Répare les fichiers abîmés de Windows avec les outils officiels de Microsoft (DISM et SFC). Un bouton « Tout réparer » fait tout dans le bon ordre. | Oui, mais seulement pour remettre les fichiers d'origine. Tes documents et tes programmes ne sont pas touchés. |
| **Programmes au démarrage** | Empêche les programmes inutiles de se lancer à l'allumage, pour un démarrage plus rapide. | Oui, et c'est annulable. Rien n'est désinstallé. |
| **Alléger et optimiser** | Enlève les publicités, les applis inutiles et règle Windows pour qu'il soit plus rapide et plus calme, selon un profil au choix. | Oui, et c'est annulable. |
| **Historique** | Liste tout ce que l'appli a changé sur ce PC, avec un bouton Annuler sur chaque ligne et un bouton Tout annuler. | Il sert à revenir en arrière. |

## Les 4 profils d'optimisation

Tu choisis un profil, l'appli coche les réglages correspondants et t'explique chacun d'eux. Tu peux ensuite décocher ce que tu veux garder.

| Profil | Pour qui | Ce que tu remarqueras |
| --- | --- | --- |
| **Minimum** | Tout le monde, surtout un PC neuf. | Moins de pubs et un menu Démarrer propre. Rien d'utile ne disparaît. |
| **Recommandé** | Toute personne qui travaille ou joue sur son PC. | Un PC plus rapide, plus fiable et plus calme. C'est le bon choix si tu hésites. |
| **Agressif** | Joueurs et PC modestes. | Une interface plus sobre et quelques applis secondaires en moins, pour plus de performances. |
| **Total** | Poste dédié au calcul ou à la recherche. | Certaines fonctions disparaissent vraiment (localisation, chiffrement automatique…). Pour les connaisseurs. |

Chaque profil contient le précédent : Recommandé fait tout ce que fait Minimum, et ainsi de suite.

## Tes garanties

- **Tout s'explique** : chaque réglage affiche « ce que ça fait » et « ce que ça change pour toi ».
- **Tout s'annule** : chaque changement est noté dans l'Historique, même après un redémarrage.
- **Un filet de sécurité** : un point de restauration Windows est créé avant chaque optimisation.
- **Rien n'est supprimé en douce** : les programmes au démarrage sont désactivés, pas désinstallés, et les applis retirées peuvent être remises.
- **L'essentiel est protégé** : antivirus, son, pilotes, clavier et souris ne peuvent pas être désactivés.

Seules exceptions, sans danger : les réparations SFC/DISM (elles remettent les fichiers d'origine de Microsoft)
et le nettoyage des anciennes versions de fichiers de Windows.

## Télécharger et lancer

1. Ouvre l'onglet **[Actions](https://github.com/Yokas-sys/depannage-pc/actions/workflows/build.yml)** du dépôt, puis la dernière exécution réussie de « Compilation Windows ».
2. En bas de la page, télécharge **DepannagePC-win-x64** et décompresse-le.
3. Lance **DepannagePC.exe**. Windows demande l'autorisation administrateur : c'est normal, l'appli en a besoin pour réparer et régler Windows.
4. Commence par l'écran **Diagnostic**, puis suis ses conseils.

L'appli est portable : rien à installer, elle tient sur une clé USB. Comme elle n'est pas encore signée,
Windows peut afficher « Windows a protégé votre ordinateur » : clique sur **Informations complémentaires**, puis **Exécuter quand même**.

## Évolution du projet

Toutes les versions et ce qu'elles ont apporté sont détaillées dans le **[journal des versions](CHANGELOG.md)**.

À venir : pilotage des ventilateurs en arrière-plan, nettoyage des fichiers inutiles, réparations réseau, nettoyage du registre avec sauvegarde.

---

## Pour les développeurs

Application WPF .NET 10, exe unique autonome, droits administrateur (`app.manifest`).

- **Historique** : `%ProgramData%\DepannagePC\historique.json`, dossier réservé aux administrateurs.
  L'annulation n'exécute que des opérations connues de l'appli, vérifie qu'une valeur n'a pas changé depuis,
  et supprime les clés qu'un réglage a créées. Les réglages utilisateur visent la session ouverte.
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
