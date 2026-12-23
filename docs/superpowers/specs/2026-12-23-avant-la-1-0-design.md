# Versions 0.9.1 à 0.9.4 : conception

Objectif : intégrer tout ce qui était prévu avant la 1.0. Chaque ajout est réversible, noté dans l'Historique et sans effet
sur le reste du PC.

## Réseau (v0.9.1)
- `Reseau` localise la panne dans l'ordre : carte, box, Internet, DNS, page de test. `ReglagesReseau` signale les réglages anormaux.
- `ReparationReseau` : réparation simple (cache DNS, bail DHCP) sans couper la connexion, puis réparation complète (Winsock, TCP/IP)
  précédée d'un point de restauration. Les adresses saisies à la main sont affichées avant l'accord, car elles seront effacées.
- `ServeurDns` interroge chaque service directement en UDP, sans passer par le cache de Windows. Un changement qui ne répond pas est annulé aussitôt.

## Registre (v0.9.2)
- Un nettoyage large n'accélère pas Windows et peut casser un logiciel. Seuls trois emplacements sont lus : liste des logiciels
  installés, raccourcis d'ouverture (App Paths) et lancement au démarrage (Run).
- Une entrée n'est proposée que si elle désigne un fichier dont l'absence est certaine, sur un disque interne présent.
  Windows Installer, dossier encore présent, commande ambiguë : l'entrée est conservée.

## Ventilateurs (v0.9.3)
- **Service** : le même exe, copié dans `%ProgramFiles%\DepannagePC.Ventilateurs`, car un service ne peut pas dépendre d'une clé USB.
  Ses bibliothèques sont extraites dans ce dossier, réservé aux administrateurs, et non dans le dossier temporaire de Windows.
- **Régulation** (`Regulateur`, toutes les 2 secondes) : montée rapide, descente lente, écart de 3 °C pour éviter les oscillations.
- **Sécurités**
  - Pleine vitesse dès 90 °C, jusqu'au retour à 80 °C. Aucune courbe sous 30 %, et jamais moins de ventilation quand il fait plus chaud.
  - Température illisible trois fois de suite : retour au BIOS.
  - Ventilateur arrêté : relance à pleine vitesse, vitesse minimale relevée, puis retour au BIOS et alerte.
  - Arrêt, extinction, mise en veille : retour au BIOS avant de fermer le pilote.
  - Service tué : la carte mère garde la dernière vitesse, et LibreHardwareMonitor la prendrait ensuite pour l'état d'origine.
    Une clé de registre volatile, effacée au redémarrage, le signale. Le service relancé continue de réguler, mais « rendre »
    un ventilateur signifie alors pleine vitesse, jusqu'au redémarrage du PC.
  - Pilote bloqué pendant une minute : le service s'arrête et Windows le relance.
  - LibreHardwareMonitor abandonne une commande sans le dire si la puce est occupée : le verrou commun est pris avant chaque appel.
- Pompes et carte graphique exclues.

## Compléments (v0.9.4)
- `ConseilsMateriel` : mémoire sous sa vitesse prévue, écran sous sa fréquence maximale. L'application conseille sans régler, car le BIOS
  est hors de portée et la page de Windows revient seule en arrière en cas d'écran noir. Rien n'est conseillé en cas de doute.
- `TestCharge` : refuse de commencer sans température lisible. Arrêt à 100 °C, ou à 95 °C maintenus dix secondes.
- `LogicielsProposes` : liste fermée, installée par winget. L'annulation ne désinstalle qu'un logiciel de cette liste.
- `PageHtml` : mise en page commune au bilan et au rapport.

## Limites
Les machines d'essai n'ont ni ventilateur ni capteur de température : la régulation est vérifiée sur un matériel simulé, et le service
sur son installation, sa relance et son retrait. Un essai sur de vrais PC est nécessaire avant la 1.0.
