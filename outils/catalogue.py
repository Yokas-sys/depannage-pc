import json, sys
regs=json.load(open(sys.argv[2] if len(sys.argv)>2 else 'regs.json'))
ORDRE=["Minimum","Recommande","Agressif","Total",""]
# id, categorie, nom, ce que ça fait, ce que ça change pour toi, risque, profil
C=[
# ---------- Minimum ----------
("Disable_Windows_Suggestions","Publicité","Désactiver les suggestions et publicités de Windows",
 "Empêche Windows d'installer des applications promotionnelles sans accord et retire les « conseils » publicitaires du menu Démarrer, des Paramètres et des notifications.",
 "Aucune application n'est supprimée. Les publicités et les suggestions sont moins nombreuses.","Faible","Minimum"),
("Disable_Lockscreen_Tips","Publicité","Retirer les astuces de l'écran de verrouillage",
 "Conserve l'image de fond et retire les textes et liens promotionnels affichés dessus.","Aucun changement visible à part l'absence de ces textes.","Faible","Minimum"),
("Disable_Settings_365_Ads","Publicité","Retirer les publicités Microsoft 365 des Paramètres",
 "Masque les encarts qui incitent à s'abonner à Microsoft 365 sur la page d'accueil des Paramètres.","Aucune, hormis des publicités en moins.","Faible","Minimum"),
("Disable_Telemetry","Confidentialité","Réduire la télémétrie et la publicité ciblée",
 "Envoie à Microsoft le minimum de données de diagnostic, désactive l'identifiant publicitaire, l'historique d'activité, et l'envoi des données de diagnostic en arrière-plan.",
 "L'utilisation du PC ne change pas. Windows peut afficher « Certains paramètres sont gérés par votre organisation » sur la page Confidentialité : ce message provient de ce réglage et ne signale pas un piratage.","Faible","Minimum"),
("Disable_Update_ASAP","Windows Update","Ne pas recevoir les nouveautés en avant-première",
 "Windows n'installe plus les nouvelles fonctions dès leur sortie, souvent moins testées.","Les mises à jour de sécurité continuent normalement. Les nouveautés arrivent un peu plus tard, une fois stabilisées.","Faible","Minimum"),
# ---------- Recommandé ----------
("Disable_Copilot","IA","Désactiver Copilot","Retire l'assistant Copilot de la barre des tâches et de Windows.",
 "Le bouton Copilot disparaît. Copilot reste accessible sur le web.","Faible","Recommande"),
("Disable_AI_Recall","IA","Désactiver Recall","Empêche Windows de prendre des captures d'écran régulières de l'activité pour la consulter plus tard.",
 "Recall et « Cliquer pour faire » ne sont plus disponibles. Gain en confidentialité et en espace disque.","Faible","Recommande"),
("Disable_AI_Service_Auto_Start","IA","Ne plus lancer le service IA au démarrage","Le service IA de Windows ne démarre que si une application en a besoin.",
 "Un service de moins au démarrage. Les fonctions IA restent possibles à la demande.","Faible","Recommande"),
("Disable_Bing_Cortana_In_Search","Recherche","Recherche locale uniquement (sans Bing)","La recherche du menu Démarrer ne cherche plus sur Internet, seulement sur le PC.",
 "Plus de résultats web dans le menu Démarrer : la recherche est plus rapide et plus privée. Les recherches sur le web se font dans le navigateur.","Faible","Recommande"),
("Disable_Widgets","Barre des tâches","Désactiver les widgets (actualités, météo)","Retire le panneau d'actualités et de météo de la barre des tâches.",
 "L'icône météo et le panneau d'actualités disparaissent. Moins de processus en arrière-plan.","Faible","Recommande"),
("Disable_Startup_Delay","Performance","Lancer les programmes de démarrage sans attendre","Windows attend normalement quelques secondes après l'ouverture de session avant de lancer les programmes de démarrage.",
 "Les programmes habituels apparaissent plus vite après l'allumage.","Faible","Recommande"),
("Enable_End_Task","Confort","Ajouter « Fin de tâche » au clic droit de la barre des tâches","Ajoute une option pour fermer de force une application bloquée, sans ouvrir le Gestionnaire des tâches.",
 "Une option supplémentaire dans le menu du clic droit sur une application de la barre des tâches.","Faible","Recommande"),
("Show_Extensions_For_Known_File_Types","Sécurité","Afficher les extensions des fichiers","Affiche la fin du nom des fichiers (.pdf, .exe, .docx...).",
 "Les noms de fichiers sont un peu plus longs. Un fichier trompeur devient facile à repérer, par exemple « facture.pdf.exe ».","Faible","Recommande"),
# ---------- Agressif ----------
("Disable_Edge_Ads_And_Suggestions","Navigateurs","Retirer les publicités, actualités et achats d'Edge","Désactive le fil d'actualités, l'assistant d'achat, Microsoft Rewards et les suggestions dans Edge.",
 "Edge affiche « Votre navigateur est géré par votre organisation » : ce message est normal et provient de ce réglage.","Faible","Recommande"),
("Disable_Edge_Startup","Navigateurs","Empêcher Edge de fonctionner en arrière-plan","Edge ne se précharge plus à l'ouverture de session et se ferme complètement.",
 "Moins de mémoire utilisée. Edge met une seconde de plus à s'ouvrir. Même message « géré par votre organisation » dans Edge.","Faible","Recommande"),
("Disable_Edge_AI_Features","IA","Désactiver les fonctions IA d'Edge","Retire Copilot et les fonctions IA intégrées à Edge.","Edge affiche « géré par votre organisation ».","Faible","Agressif"),
("Disable_Chrome_AI_Features","IA","Désactiver les fonctions IA de Chrome","Retire les fonctions IA intégrées à Google Chrome.","Chrome peut afficher « Géré par votre organisation ».","Faible","Agressif"),
("Disable_Paint_AI_Features","IA","Désactiver les fonctions IA de Paint","Retire Cocréateur, la génération d'images et les autres fonctions IA de Paint.","Paint garde tous ses outils classiques.","Faible","Agressif"),
("Disable_Notepad_AI_Features","IA","Désactiver les fonctions IA du Bloc-notes","Retire la réécriture et le résumé par IA du Bloc-notes.","Le Bloc-notes reste identique pour écrire.","Faible","Agressif"),
("Disable_Start_WebView2","Performance","Alléger la recherche du menu Démarrer","Utilise un affichage plus simple pour la recherche du menu Démarrer.","Moins de mémoire utilisée ; l'apparence de la recherche peut légèrement changer.","Faible","Recommande"),
("Disable_Explorer_Preloading","Performance","Ne pas précharger l'Explorateur de fichiers","Windows ne garde plus l'Explorateur en mémoire quand aucune fenêtre n'est ouverte.","Un peu de mémoire libérée ; la première fenêtre de l'Explorateur s'ouvre une fraction de seconde plus lentement.","Faible","Recommande"),
("Disable_DVR","Jeux","Désactiver l'enregistrement de jeu en arrière-plan","Désactive l'enregistrement automatique des dernières minutes de jeu.","Un peu plus de performances en jeu. L'enregistrement des parties avec l'outil de Windows n'est plus disponible.","Faible","Agressif"),
("Disable_Fast_Startup","Système","Désactiver le démarrage rapide","Chaque extinction devient un arrêt complet au lieu d'une mise en veille partielle.",
 "Corrige de nombreux dysfonctionnements de pilotes et de mises à jour bloquées. L'allumage prend quelques secondes de plus.","Faible","Recommande"),
("Disable_Delivery_Optimization","Windows Update","Ne pas partager les mises à jour avec d'autres PC","Le PC n'envoie plus de parties de mises à jour aux autres ordinateurs via Internet.","Réduit l'utilisation de la connexion. Les mises à jour sont toujours reçues.","Faible","Recommande"),
("Prevent_Auto_Reboot","Windows Update","Pas de redémarrage automatique pendant l'utilisation","Windows télécharge et installe les mises à jour, mais attend un redémarrage manuel.",
 "Plus de redémarrage inattendu. Redémarrez le PC lorsque Windows le demande. La page Windows Update affiche « géré par votre organisation ».","Faible","Recommande"),
("Disable_Device_Auto_App_Download","Windows Update","Bloquer l'installation automatique des logiciels constructeurs","Empêche Windows d'installer automatiquement les logiciels fournis par les fabricants (Armoury Crate, Lenovo Vantage, logiciels de souris...).",
 "Les pilotes s'installent toujours. Les logiciels compagnons (souris RGB, utilitaires constructeur) devront être installés manuellement si nécessaire.","Moyen","Agressif"),
("Disable_Sticky_Keys_Shortcut","Confort","Désactiver le raccourci des touches rémanentes","Supprime la fenêtre qui s'affiche après 5 appuis sur Maj.","Plus de fenêtre inattendue en jeu. La fonction reste activable dans les paramètres d'accessibilité.","Faible","Agressif"),
("Disable_Modern_Standby_Networking","Système","Désactiver le réseau pendant la veille","Le PC ne reste plus connecté à Internet pendant la veille moderne.","Économise la batterie des portables. Les e-mails et les notifications n'arrivent qu'à la sortie de veille.","Faible","Agressif"),
("Disable_Transparency","Apparence","Désactiver la transparence","Remplace les effets de flou et de transparence par des couleurs pleines.","Interface un peu plus fluide sur les PC modestes, apparence plus sobre.","Faible","Agressif"),
# ---------- Total ----------
("Disable_Game_Bar_Integration","Jeux","Désactiver la Xbox Game Bar","Désactive la Game Bar (Win+G) et ses notifications.","Plus de superposition Xbox en jeu ni de capture avec Win+G.","Moyen","Agressif"),
("Disable_Animations","Apparence","Désactiver les animations","Désactive les animations des menus, des listes et des info-bulles.","Interface plus réactive, sans effets de transition. Les autres préférences visuelles ne changent pas. Pris en compte à la prochaine ouverture de session.","Faible","Agressif"),
("Disable_Location_Services","Confidentialité","Désactiver la localisation","Désactive la localisation pour Windows et toutes les applications.","La météo locale, les cartes et « Localiser mon appareil » ne fonctionnent plus.","Moyen","Total"),
("Disable_Find_My_Device","Confidentialité","Désactiver « Localiser mon appareil »","Le PC n'envoie plus sa position au compte Microsoft.","Il ne sera plus possible de localiser le PC en cas de perte ou de vol.","Moyen","Total"),
("Disable_Bitlocker_Auto_Encryption","Système","Empêcher le chiffrement automatique BitLocker","Windows ne chiffre plus automatiquement le disque lors d'une réinstallation.",
 "Ne déchiffre pas un disque déjà chiffré. Sans chiffrement, le contenu du disque est lisible en cas de vol.","Moyen","Total"),
("Disable_Driver_Updates","Windows Update","Bloquer les pilotes via Windows Update","Windows Update n'installe plus de pilotes.",
 "Utile seulement si un pilote récent pose problème. Les pilotes devront ensuite être mis à jour manuellement.","Élevé","Total"),
("Disable_Enhance_Pointer_Precision","Confort","Désactiver l'accélération de la souris","La souris se déplace exactement selon le geste, quelle que soit la vitesse.","Utile en jeu. Il peut être nécessaire d'augmenter la vitesse du pointeur. Pris en compte à la prochaine ouverture de session.","Faible","Agressif"),
# ---------- À la carte (goûts personnels, hors profils) ----------
("Disable_Show_More_Options_Context_Menu","Personnalisation","Clic droit complet (style Windows 10)","Affiche directement le menu du clic droit complet, sans « Afficher plus d'options ».","Le menu redevient celui de Windows 10. Nécessite de redémarrer l'Explorateur.","Faible",""),
("Align_Taskbar_Left","Personnalisation","Aligner la barre des tâches à gauche","Place le bouton Démarrer et les icônes à gauche, comme avant.","Seule l'apparence change.","Faible",""),
("Disable_Chat_Taskbar","Personnalisation","Retirer l'icône Conversation","Retire le raccourci Teams Conversation de la barre des tâches.","Seule l'apparence change.","Faible",""),
("Hide_Taskview_Taskbar","Personnalisation","Retirer le bouton Vue des tâches","Retire le bouton des bureaux virtuels. Win+Tab fonctionne toujours.","Seule l'apparence change.","Faible",""),
]
EXCLURE={("Disable_Telemetry","Spynet")}  # on ne touche pas à l'envoi d'échantillons de Windows Defender
out=[]
for f,cat,nom,fait,change,risque,profil in C:
    ops=[]
    src=regs.get(f)
    if f=="Disable_Widgets":
        ops=[{"Action":"Ecrire","Ruche":"LocalMachine","Cle":"SOFTWARE\\Policies\\Microsoft\\Dsh","Nom":"AllowNewsAndInterests","Type":"DWord","Valeur":"0"}]
    else:
        for o in src:
            k=o['key']
            if any(f==a and b in k for a,b in EXCLURE): continue
            for p,h in (("HKEY_CURRENT_USER\\","CurrentUser"),("HKEY_LOCAL_MACHINE\\","LocalMachine"),("HKEY_CLASSES_ROOT\\","Classes"),("HKEY_USERS\\","Users")):
                if k.startswith(p):
                    hive=h; sub=k[len(p):]
                    if h=="Classes": hive="LocalMachine"; sub="SOFTWARE\\Classes\\"+sub
                    break
            else: sys.exit(f"ruche {k}")
            if o['op']=='set': ops.append({"Action":"Ecrire","Ruche":hive,"Cle":sub,"Nom":o['name'],"Type":o['type'],"Valeur":str(o['value'])})
            elif o['op']=='deletevalue': ops.append({"Action":"Supprimer","Ruche":hive,"Cle":sub,"Nom":o['name']})
            else: sys.exit(o)
    assert ops, f
    out.append({"Id":f,"Categorie":cat,"Nom":nom,"CeQueCaFait":fait,"CeQueCaChange":change,"Risque":risque,"Profil":profil,"Operations":ops})

G={
"jeu":("Jeu ou application promotionnelle installée automatiquement par Windows ou le fabricant.","Libère de l'espace et évite des mises à jour inutiles. La progression enregistrée en ligne est conservée. Réinstallable depuis le Store."),
"bing":("Application d'informations Bing (actualités, finance, sport...), qui affiche le même contenu que le web.","Les mêmes informations restent accessibles dans le navigateur."),
"obsolete":("Application Microsoft peu utilisée, abandonnée ou purement promotionnelle.","Aucune gêne pour la plupart des utilisateurs. Réinstallable depuis le Store."),
"grandpublic":("Application de service en ligne préinstallée (streaming, réseau social...).","À retirer uniquement si elle n'est pas utilisée. Le service reste accessible sur son site web, et l'application est réinstallable depuis le Store."),
"utilitaire":("Application Microsoft d'usage courant pour certains (météo, cartes, courrier, Xbox...).","L'application n'est plus disponible. La plupart ont un équivalent web. Réinstallable depuis le Store."),
"outil":("Outil de Windows couramment utilisé (pense-bêtes, alarmes, OneNote...).","À retirer uniquement si elle n'est pas utilisée."),
"constructeur":("Application d'accueil ou d'enregistrement du fabricant du PC.","Aucun impact sur le matériel ni les pilotes."),
}
A=[ # id, nom, groupe, profil
]
def add(profil,groupe,items):
    for i,n in items: A.append((i,n,groupe,profil))
add("Minimum","jeu",[("king.com.CandyCrushSaga","Candy Crush Saga"),("king.com.CandyCrushSodaSaga","Candy Crush Soda Saga"),("king.com.BubbleWitch3Saga","Bubble Witch 3"),("Asphalt8Airborne","Asphalt 8"),("CaesarsSlotsFreeCasino","Caesars Slots"),("COOKINGFEVER","Cooking Fever"),("DisneyMagicKingdoms","Disney Magic Kingdoms"),("FarmVille2CountryEscape","FarmVille 2"),("HiddenCity","Hidden City"),("MarchofEmpires","March of Empires"),("flaregamesGmbH.RoyalRevolt","Royal Revolt"),("NYTCrossword","NYT Crossword"),("ACGMediaPlayer","ACG Media Player"),("ActiproSoftwareLLC","Actipro"),("CyberLinkMediaSuiteEssentials","CyberLink Media Suite"),("PhototasticCollage","Phototastic Collage"),("PicsArt-PhotoStudio","PicsArt"),("PolarrPhotoEditorAcademicEdition","Polarr"),("Sidia.LiveWallpaper","Live Wallpaper"),("WinZipUniversal","WinZip Universal"),("OneCalendar","One Calendar"),("Flipboard","Flipboard"),("AutodeskSketchBook","SketchBook"),("DrawboardPDF","Drawboard PDF"),("AdobeSystemsIncorporated.AdobePhotoshopExpress","Photoshop Express"),("Amazon.com.Amazon","Amazon")])
add("Minimum","bing",[("Microsoft.BingFinance","Finance (Bing)"),("Microsoft.BingFoodAndDrink","Cuisine (Bing)"),("Microsoft.BingHealthAndFitness","Santé (Bing)"),("Microsoft.BingNews","Actualités (Bing)"),("Microsoft.BingSports","Sports (Bing)"),("Microsoft.BingTravel","Voyages (Bing)"),("Microsoft.BingTranslator","Traducteur (Bing)")])
add("Minimum","obsolete",[("Microsoft.3DBuilder","3D Builder"),("Microsoft.Microsoft3DViewer","Visionneuse 3D"),("Microsoft.Print3D","Print 3D"),("Microsoft.MixedReality.Portal","Portail de réalité mixte"),("Microsoft.Office.Sway","Sway"),("Microsoft.OneConnect","Forfaits mobiles"),("Microsoft.Messaging","Messages"),("Microsoft.MicrosoftPowerBIForWindows","Power BI"),("Microsoft.Getstarted","Astuces / Prise en main"),("Microsoft.WindowsFeedbackHub","Hub de commentaires"),("Microsoft.SkypeApp","Skype (abandonné)"),("Microsoft.XboxApp","Xbox (ancienne application)"),("Microsoft.Windows.DevHome","Dev Home"),("Microsoft.549981C3F5F10","Cortana (abandonnée)"),("MicrosoftTeams","Teams personnel (ancien)"),("Microsoft.PCManager","PC Manager"),("Microsoft.MicrosoftPCManager","PC Manager"),("Microsoft.Windows.AIHub","AI Hub"),("Microsoft.NetworkSpeedTest","Test de débit"),("Microsoft.MicrosoftOfficeHub","Microsoft 365 (raccourci Office)"),("Clipchamp.Clipchamp","Clipchamp (montage vidéo)"),("Microsoft.MicrosoftSolitaireCollection","Solitaire Collection (avec publicités)")])
add("Agressif","grandpublic",[("4DF9E0F8.Netflix","Netflix"),("SpotifyAB.SpotifyMusic","Spotify"),("BytedancePte.Ltd.TikTok","TikTok"),("Facebook.Instagram","Instagram"),("FACEBOOK.FACEBOOK","Facebook"),("AmazonVideo.PrimeVideo","Prime Video"),("Disney.37853FC22B2CE","Disney+"),("LinkedInforWindows","LinkedIn"),("Duolingo-LearnLanguagesforFree","Duolingo"),("HULULLC.HULUPLUS","Hulu"),("iHeartRadio","iHeartRadio"),("PandoraMediaInc","Pandora"),("SlingTV","Sling TV"),("TuneInRadio","TuneIn Radio")])
add("Agressif","utilitaire",[("Microsoft.BingWeather","Météo"),("Microsoft.WindowsMaps","Cartes"),("Microsoft.ZuneVideo","Films et TV"),("Microsoft.Todos","To Do"),("Microsoft.MicrosoftJournal","Journal"),("Microsoft.PowerAutomateDesktop","Power Automate"),("Microsoft.windowscommunicationsapps","Courrier et Calendrier (ancien)"),("Microsoft.People","Contacts"),("Microsoft.OutlookForWindows","Outlook (nouveau)"),("Microsoft.YourPhone","Lien avec Windows (téléphone)"),("MicrosoftWindows.CrossDevice","Expérience multi-appareils"),("Microsoft.GamingApp","Xbox"),("Microsoft.XboxGameOverlay","Xbox Game Bar (ancien)"),("Microsoft.XboxGamingOverlay","Xbox Game Bar"),("Microsoft.BingSearch","Recherche Bing"),("MicrosoftCorporationII.Windows365","Windows 365"),("Microsoft.Whiteboard","Whiteboard"),("Microsoft.StartExperiencesApp","Suggestions du menu Démarrer"),("Microsoft.M365Companions","Compagnons Microsoft 365")])
add("Agressif","constructeur",[("AD2F1837.HPJumpStarts","HP JumpStart"),("AD2F1837.HPWelcome","HP Welcome"),("AD2F1837.HPConnectedMusic","HP Connected Music"),("AD2F1837.HPConnectedPhotopoweredbySnapfish","HP Connected Photo"),("AcerIncorporated.AcerRegistration","Acer Registration"),("DellInc.DellDigitalDelivery","Dell Digital Delivery"),("SAMSUNGELECTRONICSCO.LTD.SamsungWelcome","Samsung Welcome"),("LGElectronics.LGMonitorApp","LG Monitor App")])
add("Total","outil",[("Microsoft.MicrosoftStickyNotes","Pense-bêtes"),("Microsoft.WindowsAlarms","Horloge et alarmes"),("Microsoft.WindowsSoundRecorder","Enregistreur audio"),("Microsoft.Office.OneNote","OneNote"),("MSTeams","Teams (peut servir au travail)"),("MicrosoftCorporationII.MicrosoftFamily","Contrôle parental (Family)"),("AD2F1837.HPAIExperienceCenter","HP AI Experience Center")])

# ---------- Corrections DépannagePC (revue de sécurité et de fiabilité) ----------
R={r["Id"]:r for r in out}
def extraire(src, pred):
    pris=[o for o in R[src]["Operations"] if pred(o)]
    R[src]["Operations"]=[o for o in R[src]["Operations"] if not pred(o)]
    assert pris, src
    return pris
def nouveau(i,cat,nom,fait,change,risque,profil,ops):
    r={"Id":i,"Categorie":cat,"Nom":nom,"CeQueCaFait":fait,"CeQueCaChange":change,"Risque":risque,"Profil":profil,"Operations":ops}
    out.append(r); R[i]=r
# La télémétrie ne doit pas casser la dictée, l'historique Win+R ni les rapports de plantage.
nouveau("Disable_Online_Speech","Confidentialité","Désactiver la reconnaissance vocale en ligne",
 "N'envoie plus la voix aux serveurs de Microsoft.",
 "La dictée (Win+H) et l'accès vocal ne fonctionnent plus. À cocher uniquement si ces fonctions ne sont pas utilisées.","Moyen","",
 extraire("Disable_Telemetry", lambda o: o["Nom"] in ("HasAccepted","AcceptedPrivacyPolicy")))
nouveau("Disable_Start_Tracking","Confidentialité","Ne plus mémoriser les programmes lancés",
 "Windows n'enregistre plus les programmes ouverts.",
 "La liste « Les plus utilisées » du menu Démarrer et l'historique de Win+R se vident.","Faible","",
 extraire("Disable_Telemetry", lambda o: o["Nom"]=="Start_TrackProgs"))
nouveau("Disable_Error_Reporting","Confidentialité","Désactiver les rapports de plantage",
 "Désactive le service qui enregistre et envoie les rapports quand une application plante.",
 "Microsoft ne reçoit plus les rapports, et la cause d'un plantage devient plus difficile à identifier.","Moyen","Total",
 extraire("Disable_Telemetry", lambda o: "WerSvc" in o["Cle"]))
# AUOptions=4 impose une planification d'installation : seul « pas de redémarrage auto » est voulu.
extraire("Prevent_Auto_Reboot", lambda o: o["Nom"]=="AUOptions")
# Clé d'état réécrite par Windows : l'écrire ne sert à rien.
extraire("Disable_Driver_Updates", lambda o: "PolicyState" in o["Cle"])
# Drapeau interne non documenté : pas dans un profil.
R["Disable_Start_WebView2"]["Profil"]=""
R["Disable_Start_WebView2"]["CeQueCaChange"]="Moins de mémoire utilisée. Réglage interne non documenté de Windows : une future mise à jour peut le rendre inutile ou changer l'apparence de la recherche."
# Peut empêcher l'installation complète de pilotes de périphériques.
R["Disable_Device_Auto_App_Download"].update(Profil="Total",
 CeQueCaChange="Certains périphériques (imprimantes, souris, casques) peuvent ne plus s'installer complètement : leur logiciel devra être installé manuellement depuis le site du fabricant.")
R["Disable_Location_Services"]["CeQueCaChange"]="La météo locale, les cartes, « Localiser mon appareil », le fuseau horaire automatique et l'horaire automatique de l'éclairage nocturne ne fonctionnent plus."
R["Disable_Edge_AI_Features"]["CeQueCaChange"]="Edge affiche « géré par votre organisation ». La barre latérale d'Edge disparaît en entier, pas seulement Copilot."
# Animations : ne changer que les bits d'animation, pas tout le masque de préférences.
R["Disable_Animations"]["Operations"]=[{"Action":"Bits","Ruche":"CurrentUser","Cle":"Control Panel\\Desktop","Nom":"UserPreferencesMask",
 "Type":"Binary","Masque":"0E0C000002000000","Valeur":"0000000000000000"}]
for r in out:
    for o in r["Operations"]:
        if o.get("Type")=="String" and "%" in o.get("Valeur",""): o["Type"]="ExpandString"
        # Un service absent ne doit pas être créé de toutes pièces.
        if o["Cle"].upper().startswith("SYSTEM\\CURRENTCONTROLSET\\SERVICES\\"): o["SiCleExiste"]=True
out.sort(key=lambda r: ORDRE.index(r["Profil"]))
# Applis : rien dont un joueur, un travailleur ou un utilisateur de Windows 10 a besoin dans les profils courants.
DEPLACER={"Microsoft.GamingApp":"Total","Microsoft.XboxGameOverlay":"Total","Microsoft.XboxGamingOverlay":"Total",
 "Microsoft.ZuneVideo":"Total","Microsoft.OutlookForWindows":"Total","Microsoft.YourPhone":"Total",
 "DellInc.DellDigitalDelivery":"Total","Clipchamp.Clipchamp":"Recommande","Microsoft.MicrosoftSolitaireCollection":"Recommande"}
A=[(i,n,g,DEPLACER.get(i,p)) for i,n,g,p in A]
A.sort(key=lambda a: ORDRE.index(a[3]))
apps=[{"Id":i,"Nom":n,"Profil":p,"CeQueCest":G[g][0],"SiTuLaRetires":G[g][1]} for i,n,g,p in A]
json.dump({"Source":"Réglages adaptés de Win11Debloat (github.com/Raphire/Win11Debloat, licence MIT), classés par DépannagePC",
  "Profils":[
   {"Id":"Minimum","Nom":"Minimum","PourQui":"Tout le monde, et surtout un PC neuf ou fraîchement réinstallé.",
    "CeQueCaFait":"Retire les éléments superflus fournis avec Windows : jeux et applications promotionnelles, applications Bing, anciennes applications Microsoft, publicités et collecte de données.",
    "CeQueTuRemarqueras":"Un menu Démarrer propre et moins de publicités. Aucune fonction utile ne disparaît."},
   {"Id":"Recommande","Nom":"Recommandé","PourQui":"Toute personne qui travaille ou joue sur son PC et souhaite un PC agréable et fiable au quotidien.",
    "CeQueCaFait":"Profil Minimum, puis désactivation de Copilot, de Recall, de la recherche Bing, des widgets, d'Edge en arrière-plan et des redémarrages automatiques. Active l'arrêt complet du PC et accélère le démarrage.",
    "CeQueTuRemarqueras":"Un PC plus rapide et plus calme. Edge et Windows peuvent afficher « géré par votre organisation » : ce message est normal."},
   {"Id":"Agressif","Nom":"Agressif","PourQui":"Joueurs et PC modestes, pour des performances maximales.",
    "CeQueCaFait":"Profil Recommandé, puis désactivation de la transparence, des animations, de la Xbox Game Bar, de l'enregistrement de jeu et de l'IA des applications. Propose de retirer les applications grand public (streaming, réseaux sociaux, météo, cartes...). L'application Xbox et le Game Pass sont conservés.",
    "CeQueTuRemarqueras":"Une interface plus sobre et quelques applications secondaires en moins. Les fonctions essentielles sont conservées."},
   {"Id":"Total","Nom":"Total","PourQui":"Poste dédié au calcul ou à la recherche, avec le minimum de programmes en arrière-plan.",
    "CeQueCaFait":"Profil Agressif, puis désactivation de la localisation, de « Localiser mon appareil », du chiffrement automatique, des pilotes via Windows Update, des logiciels constructeurs automatiques et des rapports de plantage. Retire Xbox, Outlook, Lien avec Windows et des outils courants (pense-bêtes, alarmes, OneNote, Teams).",
    "CeQueTuRemarqueras":"Certaines fonctions ne sont plus disponibles. Réservé aux utilisateurs avancés, capables de mettre à jour leurs pilotes."}],
  "Reglages":out,"Applis":apps},open(sys.argv[1],'w',encoding='utf-8'),ensure_ascii=False,indent=1)
from collections import Counter
print(Counter(r['Profil'] for r in out), Counter(a['Profil'] for a in apps), len(out), len(apps))
