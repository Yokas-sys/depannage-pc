# v0.8 : l'appli suit la méthode de Yokas

**Pourquoi.** Yokas remet les PC d'équerre toujours dans le même ordre. L'appli doit l'accompagner
dans cet ordre et l'aider à l'expliquer au client, au lieu d'aligner des outils séparés.

**Approches envisagées**
1. *Tout réécrire en assistant* : écrans neufs, mais on perd des outils déjà testés.
2. *Parcours par-dessus les écrans existants* (retenue, validée par Yokas le 22/12/2026) : chaque étape
   ouvre l'écran qui convient ; un bandeau rappelle l'étape et ramène au parcours.
3. *Tout automatique en un clic* : contraire à sa méthode, qui consiste à observer puis décider.

**Étapes de la v0.8** : observer, retirer les programmes problématiques, démarrage, alléger (débloat et
nettoyage), redémarrer puis comparer avant/après. La v0.9 ajoutera mises à jour, réparations, Snappy
Driver Installer Origin, réinstallation propre et bilan pour le client.

**Règles**
- Chaque étape peut être passée ; rien ne part sans confirmation.
- L'avancement survit au redémarrage (`%ProgramData%\DepannagePC\parcours.json`, dossier protégé).
- Les mesures « avant » sont prises au lancement du parcours, avant toute modification. La comparaison
  dit quand le redémarrage seul explique une partie du gain.
- Désinstaller n'est pas annulable : confirmation, point de restauration, liste des logiciels retirés
  avec le site de l'éditeur. L'appli ne sait pas si un antivirus est payé : elle pose la question, puis
  contrôle que Defender a pris le relais.
- Pas de désinstalleur maison : BCUninstaller portable, téléchargé à la demande, empreinte vérifiée,
  supprimé à la fin du parcours. Version 6.2.0, car la 6.3 portable n'existe qu'en .7z, que .NET et
  Windows 10 ne savent pas ouvrir.
- Nettoyage : uniquement des fichiers anciens de dossiers connus, sans jamais suivre un lien vers
  l'extérieur (l'appli est administrateur, le dossier Temp ne l'est pas).

**Hors périmètre** : ventilateurs, réseau, registre ; caches des navigateurs (ils se remplissent de
nouveau aussitôt et le web est plus lent entre-temps).
