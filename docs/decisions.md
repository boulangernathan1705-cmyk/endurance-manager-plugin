# Décisions et idées refusées

Ce que Nathan a décidé, avec la date. Les idées refusées ne sont pas à reproposer.

## Manière de travailler

- 26/11/2026 : ChatGPT, Claude, GitHub Copilot ou toute autre IA autorisée utilisent une base de connaissances commune sur GitHub, sans communication automatisée entre elles. Nathan pilote le produit par demandes et itérations, sans coder ; les agents prennent en charge la réalisation technique. Voir [ai-workflow.md](ai-workflow.md).

- Nouvelle fonction ou nouvel écran : proposer et dessiner ensemble d'abord (efficace, joli, ergonomique), coder après
  accord. Petites corrections : directement.
- Toujours spécifique à LMU, jamais de règle iRacing.
- Un seul chantier à la fois sur le plugin.
- 22/11/2026 : le plugin vit dans son propre dépôt GitHub (celui-ci), pour travailler depuis un téléphone, avec ChatGPT
  ou seul, sans le PC de Nathan. `main` = ce que les pilotes installent, une branche par sujet, PR validée par Nathan.
- 23/11/2026 : on travaille **uniquement sur GitHub** (compilation par la CI, zip « Test PR #N »), jamais dans les
  dossiers du PC, même depuis le PC : une session avait repris une vieille copie locale.
- 22/11/2026 : numérotation repartie de 0.1.0 (« c'est un début qu'on va beaucoup travailler »).
- 22/11/2026 : le mur des stands ne sera **pas** un dash Dash Studio (trop dur à rendre fidèle). Il garde les mêmes
  informations, venues du plugin, affichées à la façon de LMU Drive (page ou fenêtre à lui). Proposition en cours.

## Produit

- 18/10/2026 : préparer les endurances (mémo d'équipe : énergie, pneus, arrêts), pas d'overlay de course type radar ou
  classement (l'équipe en a déjà). Un overlay SimHub pour les essais est voulu.
- Données brutes uniquement, aucun conseil. L'ancienne version (retirée du site en v1.51) a échoué parce qu'elle était
  trop compliquée et donnait des conseils.
- L'énergie virtuelle est le facteur limitant (pas les tours par plein) : montrer la longueur du relais → la conso à
  tenir. Énergie visée = 100 % / tours par relais.
- Temps et usure visés : w × ma moyenne + (1 − w) × moyenne de l'équipe, w = min(1, mes tours / (2 × tours par relais)).
  Tours > 107 % du meilleur exclus.
- Une couleur par pilote, la moyenne de l'équipe en blanc, le meilleur en violet.
- 18/11/2026 : un seul plugin qui fait tout, en modules activables (pas de plugins séparés).
- 19/11/2026 : le plugin doit marcher sans le site ; le lien au site est optionnel. Deux groupes de modules « Pour moi »
  et « Avec mon équipe ». Parcours guidé au premier lancement. D'abord que ça marche, la direction artistique du site
  en dernier.
- 19/11/2026 : FMT companion doit être dans le plugin, entier, comme un module qu'on coupe. Les commandes refaites
  doivent être identiques à la 0.5, jamais simplifiées.
- 19/11/2026 : l'écran des profils doit être simple (pas de tableau des rôles TC+/TC−).
- 22/11/2026 : profils = 1er appui sur le bouton, un popup montre ce qui change ; 2e appui dans les 5 s, appliqué ;
  appui de 2 s, mémorisé. Le popup se place où on veut (« Placer le popup »).
- 22/11/2026 : version renumérotée 0.1 (un début, beaucoup de travail à venir).
- Pas de barre de défilement horizontale (tables lisibles à 390 px de large). Textes d'explication au minimum, pas de
  « il y a X s ».

## Mur des stands

- Pour les coéquipiers qui regardent, et lisible par le pilote en roulant. Écran 2560 × 1440.
- 22/11/2026 : plus de Dash Studio (trop dur à rendre fidèle). Le mur est une page ouverte par le plugin dans une fenêtre
  qu'on place et redimensionne où on veut (15″ à 27″), et la même adresse sur tablette. Disposition fixe, réduite à la
  taille de la fenêtre comme un dash, jamais réarrangée. Mêmes données que SimHub.
- Alertes : seul le cadre concerné clignote, jamais de fenêtre ou de message qui masque le reste.
- Piste à plat sur une seule ligne (pas une ligne par catégorie), notre voiture plus grosse au milieu. Trois couleurs
  fixes par secteur : S1 citron vert `#c6ff00`, S2 blanc `#ffffff`, S3 menthe `#1de9b6`.
- Partage équitable = règle LMU Online (chaque pilote ≥ floor(50 % / N des tours de l'équipe)).
- Plugin à 1 Hz vers le site (10 Hz quand quelqu'un regarde la télémétrie).

## Refusé (ne pas reproposer)

- Exclure un tour avec un bouton du volant ; marquer les tours sous FCY.
- Date de la dernière séance par pilote ; tours avant un seuil d'usure ; jour et nuit côte à côte.
- Mur : onglet télémétrie dédié, référence d'essai perso, reconstitution des relais adverses, journal de course, courbe
  d'énergie, replay, voix, alerte prochain pilote, bac à sable, OBS, simulation du classement final, coût de
  l'économie d'énergie, coût de l'usure, undercut, cases devant/derrière, bande de rejoin par tour, fantôme sur la carte.
- Couleurs selon la performance sur la piste à plat.
- Mur « tout autour de la time line » et mur v1 (« ressemble à ce qu'on a déjà fait »).
- Un dash Dash Studio qui ne ressemble pas à la maquette validée.


## Centre cockpit (27/11/2026)

- Organisation validée : Dashs & Overlays, Commandes & Black box (Stream Deck inclus), Profils voiture, Mur des stands, Mémo et partage équipe. Conserver la DA actuelle du site et les fonctionnalités existantes.
- Dash Studio et Control Mapper restent les référentiels natifs ; pas de moteur d'affichage ni de mapping parallèle. Objectif de gestion directe depuis le plugin uniquement après vérification de la compatibilité avec SimHub réel. Remplace le principe antérieur selon lequel l'association des boutons ne devait se faire que dans Control Mapper, sans autoriser d'écriture non vérifiée.
- Mur des stands : chantier d'audit indépendant, pas de refonte visuelle dans la réorganisation.


## Consolidation 0.3.0 (28/11/2026)

- Recharge (regen) : lue au stand et 20 s après la sortie des stands (Nathan : « la lecture se fait en sortie des
  stands et plus après en course »), montrée comme dernière valeur connue avec son heure, jamais une valeur inventée.
- Mise à jour : jamais d'installation automatique sans manifeste signé ; pas de contournement. Sans clé : manuel.
- Fréquences de télémétrie gardées (10 Hz, mur 1 + 9 messages/s) : aucune réduction sans mesure qui la justifie.
- Le suivi de configuration ne prétend jamais qu'un matériel marche : ce que le plugin ne voit pas, le pilote le confirme.

## Simplicité cockpit (29/11/2026)

- Validé : cinq rubriques principales (Accueil, Affichages, Commandes, Mon équipe, Paramètres), une seule interface avec réglages avancés repliés plutôt que deux modes. Les fonctions inutilisées ne doivent pas encombrer l'écran. Une fonction garde un emplacement logique ; l'accueil sert à lancer et à signaler les étapes restantes. Cette navigation remplace celle du 27/11 sans supprimer les fonctionnalités.
- Les écrans natifs Windows, les rotaries et les anciens affichages SimHub sont regroupés par usage, mais le moteur USB dédié et Dash Studio restent distincts tant que leur intégration n'est pas validée. Le Race Dash est abandonné (30/11/2026) : ne pas le reproposer.

## Mur pilote V9.1 (01/12/2026)

- Priorité à la lecture depuis le cockpit : agrandir les noms, chronos, gommes, lignes du classement, pneus et relatif, conserver les cadres fixes et toutes les colonnes. Défilement vertical du classement pour grandes grilles.
- Trafic : catégorie du pilote au milieu, autres catégories sur niveaux stables, stands distincts et limités à leur portion sur le tour (remplace le choix de ligne unique). À défaut de bornes officielles, tracer uniquement une projection estimée explicitement signalée. Drapeaux jaunes : rechercher les sources officielles LMU/SimHub, distinguer incident estimé et drapeau officiel avant validation technique.

## 01/12/2026 — Pit Wall Foundation
Conserver V9.1 comme référence de développement, ne pas lancer de V10 graphique. Consolider les acquis avant publication. Mêmes sources et règles de calcul pour les deux murs, interfaces distinctes, cadres fixes du pilote, pas de modification visuelle du mur équipages. Référentiel et procédure de validation : [pit-wall-foundation.md](pit-wall-foundation.md).


## Distribution du plugin (02/12/2026)
- Choix Stable/Bêta supprimé, y compris en mode développeur. Les mises à jour automatiques ne lisent que le site officiel, indépendamment de la liaison. Tests locaux par ZIP de PR ; après validation, publication normale sur dev puis main du site. Retour arrière conservé. La vérification taille/SHA-256 reste obligatoire ; décision du 01/12 de faire confiance au site en l'absence de clé de signature maintenue.


## Ergonomie cockpit — validation du 02/12/2026
- Une seule PR pour les pages validées ; Volant & Black Box à traiter à part, pas de modification de son moteur.
- Les murs pilote et équipage sont distingués dans Affichages ; la connexion et les autorisations de partage restent dans Partager. Le mur équipage ouvre la page web existante.

- Rotaries : liste de positions éditable, apprentissage individuel conservé et apprentissage groupé séquentiel ; enregistrement explicite, maximum quatre.


### 02/12/2026 — Calibration communautaire des bretelles
50 entrées et 50 sorties, 10 par direction dans les quatre familles Hypercar, LMP2 WEC/ELMS, LMP3, GT GTE/LMGT3, 3 sessions et 5 voitures, cohérence 95 % ±5 m (initiale). IA et humains, dédoublonnage des observations. Collecte facultative, arrêt après validation par layout. Phase 1 capture locale compacte, aucune modification du rendu et aucun envoi. Voir [collecte-stands.md](collecte-stands.md).

- Collecte locale des stands activée par défaut, interrupteur et compteur de passages observés à l'accueil ; arrêt et masquage après validation globale future, pas après un simple compteur brut. Plafond de stockage sans suppression automatique. Aucun envoi au site en phase de capture.

- Le moteur de collecte reste disponible pour les futurs DLC ; mise en veille par layout validé, reprise sur layout inconnu, géométrie publiée prioritaire, nettoyage ciblé des captures devenues inutiles. Ne jamais promouvoir les anciennes estimations locales en géométrie validée. Pas de retrait définitif du moteur.

- Volant & Black Box : priorité absolue à la stabilité des boutons et de l'API LMU. Correction ciblée de la vérification à trois états et du suivi de configuration, aucune refonte du moteur FMT ou des appels API ; aucune préparation automatique.

- Volant & Black Box : expliquer chaque état en français et rendre les commandes décochées retrouvables ; catalogue complet, filtre Non sélectionnées, conservation de la ligne après changement de sélection. Aucune réécriture du moteur.

- Audit commandes : lecture seule des associations existantes/rôles réutilisés, numérotation utilisateur et périphérique ; Mes associations en premier, catalogue complet, préparation avancée ciblée et retour télémétrique prudent pour tests manuels. Les identifiants historiques, la logique API de stands et les chemins d'exécution restent inchangés.

- 03/12/2026 : suivi de la collecte sur l'accueil (objectifs manquants par layout et famille), progression locale cumulée, validation géométrique distincte ; optimisation CPU sans altérer la logique des commandes ni la cadence LMU.

- 03/12/2026 : première utilisation Commandes, choix conserver les réglages (recommandé) ou repartir de zéro, sauvegarde avant écriture, confirmation explicite du reset et de l'essai réel. Pas de nouvelle obligation pour un pilote déjà confirmé. Ne jamais confondre association détectée et fonctionnement en jeu.

- 03/12/2026 : mur pilote unique, page locale embarquée ; pas de distribution ni recommandation de l'ancien Dash Studio. Migration sauvegardée et ciblée, dashs personnels conservés. Référence visuelle et moteurs existants inchangés.

- 04/12/2026 : luminosité des affichages fournis et du mur pilote : fixe ou adaptative LMU uniquement, jamais les phares. Défaut fixe 100 %, minimum adaptatif 45 % ; retour au plein éclairage si donnée inconnue. ARB LMP2/LMP3 absent de la vraie Black Box selon le pilote, autres modèles à auditer individuellement. Aucun changement de commandes ni de contrat site.

- 04/12/2026 : huit références Black Box et menu stands conditionnel, moteur API/commandes conservé. MurLancer/MurFermer indépendants du cockpit, via affectation native. Le navigateur de secours reste manuel, aucune fermeture forcée d'un navigateur externe.

- 04/12/2026 : onglet Collecte dédié au suivi par configuration, bloc détaillé retiré d'Accueil et Assistance ; interrupteur pilote dans Modules. Aucun compteur ne vaut validation. Inventaire exhaustif et registre d'analyse restent à construire.

- 04/12/2026 : inventaire de référence 18 circuits/38 configurations fourni par le pilote, IDs indépendants des noms LMU ; alias manuels pour la présentation, pas de fusion des relevés ni de réutilisation automatique des géométries.

- 04/12/2026 : reprise de la décision validée le 03/12 — source et identité SimHub communes, builds PUBLIC/DEV, deux ZIP, outils avancés DEV seuls ; aucune mise à jour PUBLIC sur DEV. Reconnaissance géométrique stricte de cartes déjà collectées, sans fusion ni validation automatique.

- 04/12/2026 : analyse locale en DEV uniquement, quatre points candidats avec preuves/dispersion et visualisation ; confirmation manuelle d'une proposition de contrôle, pas de publication de géométrie non éprouvée. La validation définitive reste distincte de l'analyse.

- 04/12/2026 : catalogue commun statique côté site (PR #997), synchronisation unique au démarrage PUBLIC/DEV, validation du téléchargement, cache hors ligne et sauvegarde ; pas de polling en course. Aucun circuit déclaré validé sans preuve. Collecte collaborative séparée.

- 08/12/2026 : logos du mur pilote par le modèle de la voiture uniquement (champ `model` ajouté en fin de ligne du
  classement, contrat `shared/live.mjs` du site mis à jour d'abord) ; jamais d'après l'équipe ou l'engagement, rond neutre
  si inconnu. Chaque cadre reste autonome : aucune donnée déplacée d'un cadre à l'autre.

## Direction artistique (12/12/2026)

- Le site et le plugin : une direction commune, avec la particularité de chacun (site « le stand de nuit », plugin
  « le cockpit »). Écran du plugin compris. Détail et écarts : [direction-artistique.md](direction-artistique.md).
- Police des dashs Dash Studio : Bahnschrift (livrée avec Windows), pas de police à installer chez les pilotes.

## Stream Deck (26/12/2026)

- Tout le profil prend le style d'un Stream Deck d'exemple reçu par Nathan : onglet de couleur en haut, valeur blanche au
  milieu, petit mot de couleur dessous ; touches pleines pour les pneus (jaune), réparations (rouge), écopes (orange),
  ailerons et calandre. Remplace le style bleu nuit et or du 24/11. Page de choix :
  https://claude.ai/artifact/HVenvrqK7bwcjsoJ9sDDpv
- Pages Stand, Stand suite et Énergie comme l'exemple ; elles remplacent Stand, Pneus et Aéro. Touche Accueil en haut à
  gauche de la page Stand, PIT (demande d'arrêt) dans la case vide de la page 2. Pilote et pressions sur la ligne du bas
  de la page Énergie. L'Accueil ouvre la page Énergie à la place de Pneus.
- « Minimum » = l'énergie pour finir la course (`Course.Strategie.VE.NecessaireArrivee_Pct`) ; un appui la met au menu,
  arrondie au-dessus. Niveaux 25, 75, 100 % en une touche ; contour blanc sur le niveau du menu. Tours donnés par
  l'énergie choisie = niveau du menu ÷ moyenne des 5 tours propres, arrondi au tour inférieur.
- Aileron AR en une touche (boucle). Aileron AV : LMU n'a pas cette ligne dans le menu des stands, touche grise avec un
  tiret. « Pneus neufs » passe au rouge sous 4 jeux.

- Après l'essai sur le MK.2 (27/12/2026, page de choix tour 2, même adresse) : la touche retour reste en haut à gauche
  de chaque sous-page, car Stream Deck y met la sienne et efface la touche qui s'y trouve (Temps pit passe en bas à
  gauche de Stand suite ; MAX quitte la page Énergie, il doublait 100 %, et PIT prend la case du bas). Pneus : touche
  sombre, rond et bord de la couleur de la gomme du jeu. « 37 T » au lieu de « 37 TOURS ». Les tours et « Minimum »
  marchent avec le Stream Deck seul (Black box sur boutons allumé) ; « Minimum » ajoute un demi-dixième avant
  d'arrondir, le besoin publié étant arrondi au dixième. Appui long ±10 % sur énergie − et +. Bord rouge qui clignote
  pour une pénalité à servir et sous 4 jeux neufs. Aperçu calibré sur la photo, il échoue si un texte déborde.
  Refusés : profil ouvert tout seul au lancement de LMU, préparer tout l'arrêt en une touche.
- Revue touche par touche, page Accueil (27/12/2026, https://claude.ai/artifact/AvQcdH4mgEzK883TY4QRy1) : règle
  « plein = actif ». Profils pleins de la couleur de la météo (sec jaune, inter gris, pluie bleu), bord blanc et
  « ACTIF », bord or et « CONSEILLÉ ». Limiteur plein vert une fois mis. PIT : onglet orange « STAND », toute orange
  avec « DEMANDÉ ». Dossiers noirs à carré blanc, nom et bord de leur couleur (comme « < » et « > »). Phares blancs
  allumés (LMU ne sépare pas OFF et AUTO). Essuie-glace plein de la couleur de l'état. Pénalité : titre vert sans
  pénalité, titre rouge dès qu'une attend, toute rouge au dernier tour ; deux lignes. Réparation (Accueil et Stand) :
  toute rouge pour tout, titre rouge pour la carrosserie, gris pour aucune. Appel de phares : carré blanc, jaune
  pendant l'appel.
- Revue touche par touche, page Stand (27/12/2026) : Accueil toute blanche à grande maison noire. 4 pneus sombre,
  onglet et grosse lettre de la couleur de la gomme, « ≠ » si elles diffèrent. « Pour finir » (ex-Minimum) : toute
  bleue avec « STAND RÉGLÉ » quand le menu suffit. Temps pit en secondes entières, très grand. Énergie − et + :
  « −1 % » et « +1 % » seulement, l'appui long ±10 % reste. « > » dit ce qui suit (« AÉRO », « RATIO, FREINS »).
  Gardés : les 4 roues, les conduits (à repenser, pas clairs), la valeur d'énergie.
- Revue touche par touche, page Stand suite (27/12/2026) : pneus neufs comme avant, toute rouge sous 4 trains.
  Aileron avant grisé « PAS DISPO AVEC CETTE VOITURE ». Freins tout rouges « CHANGER », sombres « GARDER ». Grille
  sombre à onglet jaune et grosse valeur. Ratio « −0,01 » et « +0,01 », valeur seule en grand. Aileron arrière gardé.
  Conduits : « AIR FREINS » et gros AV ou AR. Roue gardée : « = » et pastille de la gomme montée, « GARDER M »
  (`StreamDeck.Pneus.<roue>.GommeMontee`, lu dans LMU). À vérifier à la fin : la cohérence entre réglages du stand,
  réglages en roulant et actions immédiates (phares, appel, PIT, limiteur).
- Revue touche par touche, page Énergie (27/12/2026) : niveaux en grosse valeur seule, tout bleus quand le menu les
  tient. Pilote : le nom au menu puis « › » et celui qu'un appui choisit (`Deck.DriverAndNext`), gris « PILOTE SOLO »
  seul. Pressions « −1 CRAN » et « +1 CRAN », valeur avec « KPA · 4 PNEUS » (l'unité du menu est retirée).
- Revue touche par touche, pages Électronique, Châssis et Moteur (27/12/2026) : réglages en roulant en violet
  (#A78BFA), le rouge reste aux alertes. Valeur en grand et « SUR 11 » dessous, le maximum de la voiture
  (`StreamDeck.Max.*`). Noms de LMU : « TC CUT », « TC SLIP ». Profil actif retiré (il se règle sur l'Accueil).
  Châssis et Moteur en « > » avec leur contenu. Batterie hybride en grand sur Moteur.
- Revue touche par touche, pages Caméra (27/12/2026) : une action n'a pas d'onglet, grande icône blanche et nom en
  bleu dessous (un réglage garde son onglet). Une icône pour chaque touche. « SWINGMAN » met la vue, « RÉGLAGES
  SWING » ouvre sa page. Replay rangé comme un lecteur sur la ligne du milieu.
- Revue touche par touche, pages Poste et Rétros (27/12/2026) : touches du poste en actions (grande icône, nom vert).
  Le nom du rétro au centre de chaque croix. « AFFICHER RÉTRO » et « RÉGLER RÉTROS ».
- Revue touche par touche, cohérence et navigation (27/12/2026) : Électronique ouvre Châssis et Moteur (Moteur à
  2 appuis). Appel de phares en action (plus de carré blanc de dossier). Ratio turquoise : le rouge reste aux
  alertes. Règles du profil écrites dans `streamdeck/README.md`.
- Réglages en roulant à deux touches (27/12/2026, carte de choix) : + et − montrent chacun la valeur, plus de touche
  valeur seule. Deux pages au lieu de trois : Électronique (TC, TC cut, TC slip, ABS, migration, répartition) puis
  Châssis et moteur (ARB AV, ARB AR, carto, recharge, batterie).
- Lisibilité (27/12/2026, page « Lisibilité du Stream Deck ») : une touche du MK.2 fait 72 pixels, nos dessins 144.
  « SUR n » passe en taille 16, les mots gris des touches éteintes en `#9AA6B2` (contraste 7,3 pour 1). Refusés :
  retirer ou agrandir les petits mots sous les valeurs, page test de lisibilité.
- Stream Deck pour le stand seulement (27/12/2026, page « Nouvelle page Stand ») : TC, ABS, batterie, recharge et
  antiroulis passent aux molettes du volant ; pages Électronique et Châssis et moteur retirées. Le profil s'ouvre sur
  Stand, une colonne par sujet ; Stand suite, une ligne par sujet. Énergie en deux touches avec la valeur, pneus neufs
  sur Stand. Profils, limiteur, phares, essuie-glace, appel, Caméra et Poste sur une page Voiture. Niveaux d'énergie
  gardés, ouverts depuis Stand suite.

## Circuits vers la production (27/12/2026)

- Nathan envoie lui-même, quand il veut, d'un bouton dans SimHub (Collecte, DEV) : tout ce qui est validé et manque
  aux pilotes part en production, même si le plugin est relié au site de test. Détail : [stands-carte-lmu.md](stands-carte-lmu.md).

## Collecte en tableau (29/12/2026)

Choix de Nathan (page « Collecte : voir ce qui est fini ») : Mes circuits devient un tableau, une ligne par circuit et une
coche par étape (Mesures, Contrôle, Envoi, Ton mur). « Ton mur » : ✓ si le circuit est dans le catalogue actif, ↻ s'il est
envoyé et arrivera au prochain démarrage de SimHub. Les circuits finis se replient en une ligne verte. Sous un circuit en
collecte, une phrase dit ce qui manque (entrées ou sorties). Colonne Pilotes : chaque plugin dit au site la révision du catalogue qu'il
utilise (vérification de liaison, `?pit=N`) ; la Collecte lit le compte par révision (site PR #1317) et compte, pour un
circuit, les pilotes dont la révision est au moins celle de son envoi. Plugins plus anciens : pas comptés.

## Mes affichages, une ligne par chose (29/12/2026)

Nathan trouvait bizarres « Mur pilote · fenêtre » et « Mur des stands pilote » côte à côte : c'est le même mur. Choix du
29/12 (page « Simplifier Mes affichages », option « Avec le plan de mes écrans ») :
- En haut, le **plan des écrans** tel que Windows les place, avec ce que chacun affiche (vert quand c'est lancé) et la
  tablette quand le mur y est prêt. Le plan sert à voir, il ne lance rien (idée refusée le 29/12). On peut glisser
  les écrans pour les placer comme sur le bureau (Nathan, 30/12) : enregistré dans les réglages (`DisplayLayout`),
  aimanté aux bords des autres écrans, « Comme Windows » remet la place de Windows.
- **Une seule ligne « Mur des stands »** : écran du PC (fenêtre « wall » du gestionnaire) et tablette (QR, clé) dans son
  panneau, avec l'interrupteur du module. Le bouton de la ligne ouvre ou ferme le mur.
- Chaque ligne : nom (ouvre la ligne), état, un seul bouton, flèche. Groupes « Sur mes écrans », « Dans Dash Studio »,
  « Pour tous les affichages ». Le cadre « Dash EM · direct (DEV) » devient une ligne (Personnaliser dans son panneau).
- « Overlay relais » s'appelle **Tours par relais** ; « Dashs Dash Studio » devient « Dashs du plugin ».

## Commandes en une seule page (30/12/2026)

Choix de Nathan (page « Simplifier Commandes », D1 à D4 oui, D5 non) :
- **Une page, quatre lignes** comme Mes affichages : Volant & Black Box, Rotaries, Stream Deck, Profils voiture. Plus
  d'onglets ; les anciennes adresses (#bb, #rotary, #deck, #profils) ouvrent leur ligne, #commands les montre fermées.
- L'état est sur la ligne : « Prêt », ou le problème (Control Mapper, manette, LMU, à relier). Quand tout va bien, une
  phrase remplace les trois cadres LMU, Control Mapper et sortie.
- **Un réglage par ligne**, − et + ensemble (`bbSide`). La ligne ouverte garde la case et « Tester ». Filtres : Avec
  bouton, Sans bouton, Toutes ; « Pas reliées à LMU » seulement s'il y en a.
- **Profils en tableau**, en couleur ce qui diffère du premier profil ; l'exemple de popup disparaît.
- Stream Deck en trois étapes : exporter, accepter, essayer (fil Stream Deck).
- Refusé : montrer la position du rotary à côté du bouton.

## Mon équipe et Paramètres (30/12/2026)

Choix de Nathan (page « Simplifier Mon équipe et Paramètres », D1 à D3 oui) :
- **Mon équipe** : trois lignes (compte, Télémétrie Mémo, Partage en direct). « Coller mon code » n'est le gros bouton que
  sans compte ; un envoi en attente se voit sur la ligne.
- **Paramètres** : une page sans onglets. Diagnostic : « Tout va bien » ou le nom du problème. Outils et tests DEV en bas,
  absents de l'édition publique ; plus d'interrupteur « Outils développeur ». Les anciennes adresses ouvrent leur ligne.
- **Qui roule** (`TeamDriving.cs`) : lu seulement page ouverte, toutes les 30 s, par le relais du site (`/drivers`), sans
  ouvrir le direct. Personne en piste, ou relais trop ancien : rien d'affiché.

## Plus d'Accueil (30/12/2026)

Nathan : « ça fait doublon avec Mes affichages sinon on supprime l'accueil ». Choix du 30/12 : l'Accueil est supprimé.
- Le plugin **s'ouvre sur Mes affichages** ; l'ancienne adresse `#home` y mène. Quatre entrées dans le menu.
- En haut, un cadre **« À faire · N »** : mise à jour, profil Stream Deck à installer ou importer, étapes du guide tant
  qu'il n'est pas fini. Rien à faire : pas de cadre.
- L'état du site est dans Mon équipe, celui de LMU dans Paramètres › Diagnostic.
- « Tours par relais » remplace « Dashs & Overlays » partout, guide compris.

## Rangement de l'écran (27/12/2026)

Nathan trouvait l'écran compliqué (trop d'onglets, réglages mal rangés, Luminosité en page par-dessus tout). Choix du
27/12 (D1 à D8 oui, D9 à D11 non) :
- **Affichages = une seule liste** (Mes affichages) : fenêtres Windows, puis Mur des stands pilote (tablette, QR, clé),
  Overlay relais (tours par relais), Dashs Dash Studio (aperçus, installer, ouvrir), Luminosité (enregistrée tout de suite).
  Les onglets Dashs & overlays, Mur pilote et Mur équipage disparaissent ; leurs anciennes adresses ouvrent la bonne ligne.
- **Un seul interrupteur par module**, sur sa ligne ou sa page. Onglet Paramètres › Modules retiré ; le guide garde la
  liste complète. Un module coupé reste dans la liste, grisé, avec son interrupteur (note de Nathan).
- **Mon équipe** (ex Partager) : connexion, Télémétrie Mémo, Partage en direct avec « Ouvrir le mur équipage ».
- **Commandes** : état, étape, Mes commandes (catalogue), puis un seul repli « Dépannage et outils ». Onglet « Plugin »
  du catalogue : tous les boutons EM à relier (mur, profils, Black Box) et les actions SimHub, à cet endroit seulement.
- Textes en français simple : plus de « (s) », ni natif, secondaire ou liaison à l'écran.
- Rotaries : la page renvoie à Mes affichages, la ligne rotary renvoie à « Nommer les positions ».
- Même en-tête partout (nom de la rubrique, puis titre) ; Paramètres prend l'icône engrenage.
- Refusés : recherche d'un réglage, écran « En piste » qui cache les réglages, menu par moment (Préparer/Rouler/…).

## Stream Deck : page Garage (27/12/2026)

- Plan « pneu par pneu en course » choisi par Nathan : Stand et Stand suite inchangés.
- Voiture, et les vues les plus utilisées de Caméra et Poste, deviennent une seule page « Garage » (profils, limiteur,
  4 vues, FOV, VR, rétro). Caméra et Poste restent des dossiers pour le reste. Phares, essuie-glace et appel de
  phares quittent le Stream Deck : ils sont au volant.
- Puis (même soir) : PIT montre le temps d'arrêt dessous, la touche Temps pit disparaît (case libre sur Stand).
  Les 3 profils et le limiteur montent sur Stand suite ; les pressions passent sur Niveaux. Phares, essuie-glace,
  appel de phares et vue spectateur reviennent en haut du Garage. Arrêts tout prêts : refusés à nouveau.
- Touches des 4 roues : même dessin que « 4 pneus » (onglet et grande lettre dans un rond de la couleur de la gomme),
  sans le dessin du pneu. « GARDER » : « = » et une pastille de la gomme montée.
- Revue du soir, 8 choix pris par Nathan (https://claude.ai/artifact/NS23UNBMiMBTjw2xcUNxqM) :
  - l'accueil du plugin prévient quand une mise à jour apporte un nouveau profil Stream Deck ;
  - PIT aéré, vert « À L'ARRÊT » avec le temps qui descend, rouge « RENTRE CE TOUR » quand l'énergie ne tient pas un
    tour de plus ;
  - « > Garage » dans la case libre de Stand ; ratio et pressions en deux touches avec la valeur, sur Stand suite ;
    niveau 50 % ; la page Niveaux ne garde que l'énergie ;
  - « + » dans une forme pleine et « − » dans une forme vide, partout ; texte blanc sur l'onglet rouge.
- Puis Nathan supprime la page « Stand suite » : freins sur Stand ; profils, limiteur, ratio, pressions et Niveaux sur
  Garage ; air freins, aileron et calandre quittent le Stream Deck (black box).
- Pneus usés demandés par Nathan : dans la rotation avec les neufs, comme la black box (un appui long, essayé d'abord,
  est retiré).
- 0.5.5 (29/12/2026) : Stream Deck (#84) et Collecte (#85) réunis. Énergie − et + : appui bref 1 %, touche maintenue de
  10 en 10 jusqu'au relâchement (Nathan : « faut que si on maintient ça continue de faire de 10 en 10 »). Remplace
  l'appui long à un seul ±10 % et l'accélération 5, 10, 25 des mêmes rôles sur un volant.
- Pneu usé : le pourcentage restant donné par LMU (« 99 % ») à la place de « USÉ » (Nathan, 29/12/2026) ; « 4 pneus »
  montre le plus bas des quatre.
- 30/12/2026, Nathan : « on peut le mettre à jour sans que ça ajoute un profil ? ». Bouton « Mettre à jour mon profil » : les
  touches sont remplacées dans le profil installé, l'ancien est gardé en sauvegarde (`streamdeck/README.md`).
- 30/12/2026, Nathan : deux versions du profil, 15 touches et Stream Deck XL (32). Plus de touches 0 à 100 % (« inutile »).
  Les cases noires servent à mieux lire, pas à ajouter des boutons : une page remplie (pneus comme sur la voiture et vues
  directes) a été refusée le soir même.
- 30/12/2026, XL : rangée du bas choisie par Nathan (Accueil, ratio, pressions, freins, Caméra, Poste), pilote et limiteur
  sous les profils. « Accueil » ramène au menu Stream Deck du pilote.
- 30/12/2026 : page Stream Deck du plugin en trois étapes, compatibilité repliée quand tout va.

## Stream Deck : audit du 02/01/2027

Choix de Nathan après la page de décision « Gestion du Stream Deck et direction du plugin SimHub » (audit `main` `4b9a98c`, `0.5.5`), regroupés dans la PR #86 sur sa demande :
- **D1 acceptée (option A, PR #86)** : aperçu interactif des vraies vignettes du profil dans le plugin (clic sur une touche = nom, effet LMU et rôle SimHub) et **mise à jour douce** dans `DeckInstall.cs`. Seules les touches EM reconnues sont actualisées à leur position actuelle ; les déplacements faits dans Elgato, les touches personnelles et les touches supprimées sont conservés. Remplace l'écrasement complet des pages décidé le 30/12/2026.
- **D2 acceptée (option B, PR #86)** : laisser le choix entre **Essentiel** (Stand et Garage, par défaut) et **Complet** (avec Caméra, Replay, Poste et rétros) avant l'installation. Remplace le profil unique à 15 pages décidé le 27/12/2026.
- **D3 acceptée (PR #86)** : corriger les trois bugs vérifiés (`StreamDeckRoles` lisant `ControlMapperRoleName` et `rolename`, `fonctions-du-profil.txt` aligné sur le profil livré, `ProgramW6432` dans `Setup.cs`).
- **D4 acceptée (PR #86)** : détecter les mises à jour sur le vrai profil installé dans `ProfilesV3` (`em-empreinte.txt`), pas seulement sur la copie dans `Documents`.
- **D6 acceptée (option A, branche `feat/streamdeck-touches-shsdb`)** : bouton « Exporter les touches (.shsdb) » dans l'écran Stream Deck pour les pilotes sur Mini, Neo, Plus ou montage libre. Exporte les 25 touches Essentiel (24 commandes + indicateur pneus neufs) en fichiers `.shsdb` individuels avec `LISEZ-MOI.txt` dans `Documents\Endurance Manager\Touches Stream Deck`.
- **D5 refusée** (ne pas réaliser) : bouton « Tester » depuis l'aperçu du plugin.
- **D7 sans réponse** (ne rien faire) : grille Stream Deck tactile sur téléphone ou tablette.

## Dashboards : audit du 02/01/2027

Choix de Nathan après l'audit des dashboards (`main` `bed5331`, `0.5.5`) et la comparaison de symétrie :
- **D1 acceptée** : dans `src/ecran/dash-lab.html`, le cadre « Conso et fin de course » se base sur le vrai type de séance (`SessionCode` 10..13) et non sur `scenario === 'race'`, pour ne plus basculer en `AUTONOMIE EST.` / `RYTHME MOYEN` pendant les arrêts aux stands en course.
- **D2 acceptée** : dans `Pit Window B2`, distinction explicite entre fenêtre dépassée (`FIN ESTIMÉE DÉPASSÉE · RENTRE`) et arrêt déjà en cours (`ARRÊT EN COURS`, sans `SI ARRÊT MAINTENANT`).
- **D3 acceptée** : les cadres `Pit Limiter` et `Interventions` s'adaptent à la colonne centrale (`236×348 px`, alignés sur les bandes 2 et 3) sans écrasement de texte.
- **D4 acceptée** : contrastes WCAG AA sur Carburant (`#a62647`), Énergie virtuelle (`#23529c`), badge GTE (`#9c4e08`) et Pit Window (`#8fd0ff` / `#ff8b92`), agrandissement des micro-libellés et harmonisation des virgules françaises.
- **D5 acceptée** : dans `src/BlackBoxDash.cs`, traduction complète en français (`Tout réparer`, `Carrosserie`, `Suspension`, `Ne pas réparer`, `Neufs`) et suppression des `:` incohérents (`Énergie Virtuelle`, `Pneus`, conduits de freins).
- **D7 acceptée avec ajustement véhicule** : grille symétrique en 4 bandes (`12 px` de marges partout, colonnes miroir `360 / 236 / 360`, espacements `10 px`, rotatifs `+19 %` plus hauts) en gardant la silhouette voiture/dégâts agrandie dans le couloir central sans modifier les pneus ni les freins.
- **D6 refusée** : le Dash EM reste réservé à l'édition `EM_DEV` et conserve son stockage actuel.

