# DépannagePC

Outil perso tout-en-un pour dépanner des PC Windows 10/11, en un seul `.exe` portable (clé USB, rien à installer).

## Fonctions (v0.1)
- **Températures et capteurs** : CPU, GPU, carte mère, disques, ventilateurs (LibreHardwareMonitor).
- **Réparer Windows** : DISM CheckHealth / ScanHealth / RestoreHealth, SFC /scannow, nettoyage WinSxS, avec « Tout réparer ».
- **Programmes au démarrage** : activer/désactiver (mécanisme du Gestionnaire des tâches, réversible).
- **Point de restauration** en un clic, **journal** de toutes les actions (dossier `Journaux` à côté de l'exe).

## Prévu
Courbes de ventilateurs, nettoyage du registre (avec sauvegarde .reg), débloat, nettoyage disque.

## Obtenir l'exe
Onglet **Actions** du dépôt → dernière exécution « Compilation Windows » → artefact `DepannagePC-win-x64`.

L'exe demande les droits administrateur. Pour les températures CPU / carte mère, le pilote
[PawnIO](https://github.com/namazso/PawnIO) doit être installé (`winget install namazso.PawnIO`).

## Compiler soi-même
```
dotnet publish src/DepannagePC/DepannagePC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
