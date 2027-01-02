# Profil Stream Deck « Endurance Manager · Racing »

Stream Deck MK.2 (15 touches). Style et pages Stand, Stand suite, Énergie validés par Nathan le 26/12/2026, d'après un
Stream Deck d'exemple : https://claude.ai/artifact/HVenvrqK7bwcjsoJ9sDDpv (avant : maquette du 24/11/2026).

![Aperçu](apercu.png)

## Installer (pilote)

1. Logiciel Stream Deck 7.6 ou plus, SimHub 9.13.6 ou plus. Installer le plugin Stream Deck **Simhub dynamic button** :
   double-cliquer `C:\Program Files (x86)\SimHub\_Addons\StreamDeckPlugins\com.wotever.simhubdynamicbutton.streamDeckPlugin`.
2. Plugin Endurance Manager : activer **Black box sur boutons** (rôles « EM - … ») et **Réglages voiture en course**
   (rôles « EM - Profil 1/2/3 »).
3. Dans **Commandes & Black box → Stream Deck**, cliquer sur **Exporter le profil Racing**. Le fichier exporté est `Endurance Manager Racing.streamDeckProfile`.

## Ce qu'il montre

- Style : onglet de couleur en haut, valeur blanche au milieu, petit mot de couleur dessous. Pneus : touche sombre, lettre dans un rond et bord de la couleur de la
  gomme, comme dans le jeu (soft blanc, medium jaune, hard rouge, pluie bleu clair, garder gris).
- Stream Deck met toujours la touche retour en haut à gauche d'une sous-page (vu sur le MK.2 de Nathan) : le profil l'y
  place, et `build.py` refuse un retour ailleurs.
- Règles du profil (revue touche par touche de Nathan, 27/12/2026) :
  - Réglage au stand : touche sombre, onglet de couleur, valeur au milieu. Pleine quand c'est actif ou en alerte.
  - Ce qui monte et ce qui descend se voit au premier coup d'œil : « + » dans une forme pleine, « − » dans une forme vide
    (bandeau et valeur en direct pour l'énergie, le ratio et les pressions ; grand rond pour FOV, zoom, mise au point,
    exposition, ouverture).
  - Action : pas d'onglet, grande icône blanche, nom de la couleur de la famille dessous.
  - Dossier : noir à carré blanc et nom de couleur, ou « > » avec le contenu de la page suivante.
  - Couleurs : rouge = alerte ou gros travail au stand, vert plein = actif, orange = stand, bleu = énergie,
    turquoise = ratio, vert = poste, bleu clair = caméra ; gommes aux couleurs du jeu.
- Le Stream Deck sert au stand ; les réglages en roulant (TC, ABS, batterie, recharge, antiroulis) sont sur les
  molettes du volant (Nathan, 27/12/2026). Le profil s'ouvre sur Stand.
- Deux pages principales (Nathan, 27/12/2026). Stand, une colonne par sujet : pneus sur deux colonnes (AVG, AVD, ARG, ARD,
  4 pneus, pneus neufs), arrêt (PIT avec le temps d'arrêt dessous, réparations, pénalité), énergie (+ et −, chacune avec
  le niveau et les tours, appui bref ±1 %, touche maintenue de 10 en 10 ; pour finir), « > Garage », pilote, freins.
- Pneus : chaque appui passe au choix suivant du menu de LMU, pneus neufs et usés, comme la black box. Un pneu usé montre
  sa lettre dans un cercle vide et ce qu'il en reste (« 99 % »). « 4 pneus » passe les choix qu'une des roues n'a pas.
- Garage : les 3 profils, limiteur ; ratio − et +, pressions − et +, « Caméra » ; phares, essuie-glace, appel de
  phares, une case noire, « Poste ». Vues dans Caméra ; FOV, VR et rétro dans Poste.
- Air freins, aileron et calandre ne sont plus sur le Stream Deck : ils se règlent dans la black box.
- PIT : orange « DEMANDÉ » ; à l'arrêt, vert « À L'ARRÊT » et le temps restant descend (l'estimation lue avant l'arrêt,
  moins le temps passé) ; rouge « RENTRE CE TOUR » quand l'énergie (le carburant sans énergie virtuelle) ne tient pas un
  tour de plus après celui-ci, sauf si elle tient jusqu'au drapeau. Calcul : `src/DeckStop.cs`.
- Pas de touche 0, 25, 50, 75, 100 % : énergie − et + (1 %, puis de 10 en 10) et « Pour finir » suffisent (Nathan, 30/12/2026).
- Stream Deck XL (`xl_pages()` dans `build.py`, 8 × 4, profil « Endurance Manager · Racing XL ») : les mêmes commandes, vérifié
  par `build.py`. Les cases noires servent à lire de loin, jamais à ajouter des touches (Nathan, 30/12/2026) :
  l'arrêt à gauche (pneus, PIT, énergie), du noir, la voiture à droite : les 3 profils côte à côte en haut, le pilote et le
  limiteur dessous. Rangée du bas : Accueil, ratio, pressions, freins, Caméra, Poste.
  « Accueil » est l'action « Changer de profil » de Stream Deck : elle ouvre le menu du pilote, choisi dans la page Stream
  Deck du plugin et gardé d'une mise à jour à l'autre. Après un premier import, la touche n'ouvre rien tant que le profil
  n'a pas été mis à jour une fois par le plugin (ou réglé dans Stream Deck).
  Caméra réunit vues, Swingman et replay. Pas encore essayé sur un vrai Stream Deck XL.
- Pénalités : type SG/DT/TEMPS, échéance exacte issue du menu STOP/GO si disponible, sinon estimation sur trois tours observés (préfixe ~). Aucune échéance inventée si le plugin démarre avec une pénalité active. Appui = effectuer/reporter le Stop & Go. Le décompte natif et la cartographie thermique restent à confirmer en jeu.
- Phares : ON/OFF ; le mode auto/manuel doit être vérifié en jeu. Essuie-glaces : OFF/AUTO/LENT/RAPIDE.
- Une couleur par famille : voir les règles du profil plus haut.
- Toutes les touches de réglage sont des boutons dynamiques de SimHub : image SVG, valeur en direct en bas, vert quand
  c'est actif (profil appliqué, limiteur, phares, essuie-glace), appui = rôle du Control Mapper. Chaque touche se
  retouche dans SimHub (« Edit in SimHub » dans le logiciel Stream Deck).
- Valeurs en direct : propriétés SimHub (`DataCorePlugin.GameData.*`), moteur de commandes (`EnduranceManagerCommandsPlugin.Pit.*`) et
  plugin (`EnduranceManagerPlugin.Profils.N.Titre`, `.Actif`). Les niveaux TC, coupure, glisse, ABS, carto, migration, antiroulis et la répartition proviennent de `EnduranceManagerPlugin.Voiture.Reglages.*` (mémoire LMU). La régénération est une puissance lue en kW, pas un niveau de réglage. Un tiret signale une valeur indisponible lorsque la télémétrie est présente. Le rendu réel doit être validé dans SimHub.

- Ravitaillement : énergie virtuelle en % si disponible, sinon carburant en litres ; un tiret si le menu est indisponible. Les boutons +/− utilisent le choix du menu LMU existant.
- Ne jamais définir d'image personnalisée dans Stream Deck sur une action SimHub : elle bloque le rendu dynamique. Réinitialiser l'icône par défaut si nécessaire. Le SVG est exclusivement configuré dans SimHub. Les dossiers et la navigation conservent leur image fixe.
- Typographie adaptée par touche : grands chiffres pour les niveaux, police réduite pour les noms et états longs. Les tailles du moteur SimHub et le rendu sur MK.2 restent à vérifier en jeu.

## Quand le profil change

Deux déclinaisons sont livrées pour chaque taille (D2, 02/01/2027) : **Essentiel** (par défaut : `Stand` et `Garage`
sur 15 touches, page `Stand` seule sur XL, soit 24 rôles actifs de course) et **Complet** (`15 pages` sur 15 touches,
`10 pages` sur XL, avec Caméra, Swingman, Replay, Poste et rétros). Passer de l'une à l'autre depuis le plugin remplace
les pages (avec sauvegarde dans `Documents\Endurance Manager\Sauvegardes Stream Deck`).

Une mise à jour du plugin ne change pas le profil déjà importé dans Stream Deck. L'accueil le signale : « Nouveau profil
Stream Deck : mets ton profil à jour ». Depuis le 02/01/2027 (D4), la détection lit l'empreinte `em-empreinte.txt`
enregistrée directement dans le dossier du profil installé dans `ProfilesV3` (et non plus uniquement dans `Documents`) :
un profil jamais installé ne déclenche aucune alerte, et vider `Documents` ne fausse plus l'état. La détection du
logiciel Stream Deck vérifie aussi `ProgramW6432` depuis SimHub 32 bits, même fermé (D3).

« Mettre à jour mon profil » (page Stream Deck, `src/DeckInstall.cs`, mise à jour douce du 02/01/2027) actualise sur place
les touches EM du profil déjà installé, sans bouger la mise en page faite dans Stream Deck. L'écran du plugin montre aussi
un aperçu interactif des vraies vignettes du profil (onglets de pages, nom, effet LMU et rôle SimHub au clic). Ouvrir le
fichier `.streamDeckProfile` ajoute toujours un profil de plus : Stream Deck n'a pas d'import qui remplace. Ses profils
sont des dossiers (`%APPDATA%\Elgato\StreamDeck\ProfilesV3\<identifiant>.sdProfile`) au même format que notre fichier. Le
plugin demande à Stream Deck de se fermer (`streamdeck://app/quit`, jamais de force), copie l'ancien profil dans
`Documents\Endurance Manager\Sauvegardes Stream Deck`, met à jour chaque touche EM reconnue à sa position actuelle (les
touches personnelles et les touches supprimées ne sont pas touchées), écrit `em-empreinte.txt`, puis relance Stream Deck.
Si le profil installé ne contient aucune touche EM reconnue (ou lors d'un changement Essentiel ↔ Complet), le remplacement
complet sert de secours. Le profil choisi est celui utilisé en dernier parmi ceux qui portent notre nom (« … copie 1 »
compris) ; un profil renommé par le pilote n'est jamais touché. Les anciennes copies ne partent, vers la sauvegarde, que si
le pilote le coche. Refusé en piste. Le modèle est lu dans les profils (`20GAA`, `20GBA`, `20GBL` : 15 touches ; `20GAT` : XL).
Lu sur le PC de Nathan avec Stream Deck 8.0.1 ; la mise à jour elle-même reste à essayer en vrai.

## Refaire le profil

`python3 streamdeck/build.py` (avec `cairosvg`, `pillow` et la police Liberation Sans) réécrit les quatre profils
(`Endurance Manager Racing.streamDeckProfile`, `Endurance Manager Racing XL.streamDeckProfile`,
`Endurance Manager Racing Essentiel.streamDeckProfile`, `Endurance Manager Racing XL Essentiel.streamDeckProfile`),
`apercu.png` et `apercu-xl.png`, et vérifie la parité des rôles entre 15 touches et XL pour chaque déclinaison. L'aperçu
écrit le texte en direct à la taille mesurée sur le MK.2 (taille 16 de SimHub = 39 px sur 144, Arial gras) et le coupe aux
espaces comme SimHub : `build.py` échoue si un texte déborde de sa touche. Les touches sont décrites dans `PAGES`
(15 touches), `xl_pages()` (XL), `essentiel_15()` et `essentiel_32()` de `build.py`.

Format d'une touche : celui des boutons exportés par SimHub (`.shsdb`), gardé dans les réglages de l'action Stream
Deck. Lu dans les modèles de SimHub (`SimHub\StreamDeckButtonsTemplates`) et dans une touche faite par Nathan le
24/11/2026 (appui sur un rôle : `"OnPress": {"ActionMode": 3, "ControlMapperRoleName": "…"}`).

## Touches à la carte (`.shsdb`, D6 option A — 02/01/2027)

Pour les pilotes sur **Stream Deck Mini, Neo, Plus** ou tout agencement personnalisé, le bouton
**Exporter les touches (.shsdb)** (page Stream Deck, `src/commands/StreamDeckKeyExporter.cs`) extrait les **25 touches
Essentiel** (24 commandes LMU + indicateur `pneus-neufs`) directement depuis le profil Essentiel embarqué vers
`Documents\Endurance Manager\Touches Stream Deck`, avec un `LISEZ-MOI.txt` pas à pas. Chaque fichier s'importe dans
SimHub via *Edit in SimHub → Import button (.shsdb)*. Import réel à confirmer une fois dans SimHub Windows.

## Finition graphique du 28/11/2026

Boutons +/− simplifiés, valeurs de stands compactes, états de profils séparés, pilote unique grisé avec nom abrégé, demande de stand basée sur l'état de scoring et retour visuel temporaire d'appel de phares. Le cas sans autre pilote devient une commande sans changement au lieu d'une erreur. La correspondance de l'état de scoring, la détection du pilote unique et le rendu physique restent à confirmer en jeu. Aucun changement du contrat site.

Ravitaillement (29/12/2026) : appui bref = 1 %, envoyé au relâchement ; touche maintenue plus de 0,4 s = de 10 en 10 jusqu'au relâchement, reprise 150 ms après chaque écriture vérifiée. Même règle pour un bouton de volant sur ces deux rôles. Limite de sécurité de six secondes par maintien. Aucune répétition mise en file ; relâchement, erreur, suspension ou arrêt LMU arrêtent les répétitions. Une écriture déjà transmise ne peut pas être annulée. Les autres commandes ne sont pas accélérées. Les rôles Énergie suivante/précédente gardent le même nom, y compris lorsqu'ils sont associés à un bouton physique du Control Mapper. À vérifier sur SimHub réel : la durée des appuis remonte effectivement jusqu'au Control Mapper.

Le bouton Ouvrir le dossier permet de retrouver le profil exporté. L’ouverture du fichier par Windows ne constitue pas une confirmation de son import dans Stream Deck. Les tests de rejeu incluent le cas d'un pilote unique, le bornage des pas et l'annulation avant écriture. Les temps de maintien et le rendu dynamique ne peuvent être validés que sur matériel réel.

## Ajustements après essai MK.2

Retour sans logo. Demande de stand : texte calculé en C# depuis le même état scoring que la couleur (0–4 documentés dans pyLMUSharedMemory). Recharge : 0 kW est une valeur valide, et les touches sont grisées d'après la présence du moteur hybride, non d'après la valeur de régénération. La mémoire publique expose mRegen en kW, pas un indice de recharge distinct confirmé ; ne pas inventer un niveau. Phares : le mode AUTO exact reste non confirmé dans les données publiques ; OFF/AUTO évite de présenter les feux éteints comme un mode OFF certain. La propriété brute Voiture.Phares reste accessible pour confirmer les codes LMU en piste. Les deux limites sont à vérifier dans le vrai jeu. Aucun changement du contrat site.

### Initialisation de la demande d'arrêt
Le texte ON/OFF est intégré au même SVG conditionnel que la couleur, au lieu d'un champ RichLabel distinct. StreamDeck.PitRequestState est actualisé à chaque lecture scoring valide en temps réel, même avant l'état « en piste », et revient à -1 si aucune donnée valide n'est disponible. Aucun appui n'est nécessaire côté plugin pour initialiser la valeur. À confirmer dans SimHub réel : rafraîchissement automatique du bouton dynamique dès l'entrée dans la voiture.

### Recharge : lecture du niveau sélectionné (28/11/2026)
La touche Recharge ne lit plus mRegen (kW, valeur signalée incorrecte en piste). Elle affiche StreamDeck.RegenLevelText, issu de VM_REGEN_LEVEL dans CarSetupOverview, avec la conversion demandée 0 = OFF, 1–10 = 20–200 kW. Une lecture locale indépendante au maximum une fois par seconde quand la propriété est consultée et que le pilote conduit une hybride ; pas d'appel au site, pas de modification de la lecture historique GameApi.Setup, pas de changement des commandes +/−. Valeur absente, invalide ou réponse de plus de 4 secondes : tiret. Le niveau brut est disponible dans StreamDeck.RegenLevel. Limite importante : l'API peut encore renvoyer le réglage garage figé en piste même si on la relit, et le pas de 20 kW reste à vérifier sur la recharge réelle. Les tests synthétiques vérifient l'extraction et la conversion, pas la fraîcheur réelle des données LMU. Ne pas remplacer la valeur par une estimation au compteur sans validation.

### Essuie-glaces et diagnostic recharge (28/11/2026)
Les codes 0/1/2/3 sont documentés dans pyLMUSharedMemory (`lmu_data.py`, mWiperState). La touche conserve son emplacement, son identifiant et son rôle ; le texte est désormais dans le même SVG conditionnel que la couleur, à l’image de Demande stand. État absent = tiret. Le diagnostic local compare le code essuie-glaces, VM_REGEN_LEVEL lu dans le garage, mRegen brut et état moteur. Aucun compteur de clics ni modification du rôle recharge ; la source du niveau en piste reste à valider matériellement avant de modifier son affichage.

### Demande stand : état avant le premier appui (29/11/2026)
Retour en jeu : `StreamDeck.PitRequestState` vaut -1 avant le premier appui. La lecture dédiée du scoring ne dépend plus de la disponibilité de la télémétrie physique ni du drapeau realtime. Elle utilise la voiture marquée joueur, ou une correspondance unique avec le slot télémétrie du joueur local. Aucun changement de la lecture historique ni de la touche. Le diagnostic expose `StreamDeck.PitScoringRaw` et l’état converti : -1 si joueur non identifié, 0–4 pour les codes documentés, autre valeur conservée brute mais non interprétée. Les tests synthétiques couvrent le scoring avant realtime, la présence d’un adversaire, l’absence ou l’ambiguïté du joueur et les codes inconnus. Si LMU fournit encore un code inconnu, le matériel reste à vérifier : ne pas forcer OFF.

## Règles (consolidation 0.5)

- Le profil est refait par la CI à chaque PR ; l'archive est reproductible, il n'est recommité que si une touche change.
- Un changement visuel important du profil se montre d'abord en aperçu (`apercu.png` dans la PR) avant validation.
- L'export depuis le plugin n'écrase jamais un fichier différent du même nom dans Documents : l'ancien est gardé à côté,
  daté. Les profils personnels des pilotes ne sont jamais touchés.
