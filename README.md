# DépannagePC

Outil perso tout-en-un pour dépanner des PC Windows 10/11, en un seul `.exe` portable (clé USB, rien à installer).

## Principe
Tout ce que fait l'appli est réversible : chaque changement est noté dans un historique
(`%ProgramData%\DepannagePC\historique.json`) qui survit au redémarrage, avec Annuler et Tout annuler.

## Fonctions (v0.2)
- **Diagnostic** (lecture seule) : espace et santé des disques, antivirus, redémarrage en attente, durée d'allumage,
  programmes au démarrage, fichiers temporaires, points de restauration, température CPU, mémoire.
- **Historique** : annuler un changement ou tout annuler.
- **Températures et capteurs** : CPU, GPU, carte mère, disques, ventilateurs (LibreHardwareMonitor).
- **Réparer Windows** : DISM CheckHealth / ScanHealth / RestoreHealth, SFC /scannow, nettoyage WinSxS, avec « Tout réparer ».
- **Programmes au démarrage** : activer/désactiver (mécanisme du Gestionnaire des tâches, réversible), avec conseil
  par programme ; sécurité, son, pilotes, clavier/souris sont protégés.
- **Point de restauration** en un clic, **journal** de toutes les actions (dossier `Journaux` à côté de l'exe).

- **Alléger et optimiser** (v0.3) : 4 profils cumulatifs (Minimum, Recommandé, Agressif, Total), 40 réglages et ~100 applis
  préinstallées, chacun expliqué (« ce que ça fait », « ce que ça change pour toi »). Catalogue adapté de
  [Win11Debloat](https://github.com/Raphire/Win11Debloat) (licence MIT, voir `src/DepannagePC/Donnees/LICENSE-Win11Debloat.txt`).

## Prévu
Service de ventilateurs en arrière-plan (courbes + sécurité température), nettoyage, réseau,
nettoyage du registre (sauvegarde .reg, déjà prévu dans l'historique), débloat.

## Obtenir l'exe
Onglet **Actions** du dépôt → dernière exécution « Compilation Windows » → artefact `DepannagePC-win-x64`.

L'exe demande les droits administrateur. Pour les températures CPU / carte mère, le pilote
[PawnIO](https://github.com/namazso/PawnIO) doit être installé (`winget install namazso.PawnIO`).

## Compiler soi-même
```
dotnet publish src/DepannagePC/DepannagePC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
