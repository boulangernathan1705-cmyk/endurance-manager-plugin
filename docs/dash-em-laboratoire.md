# Dash EM — laboratoire visuel (07/12/2026)

Décision Nathan : travailler le visuel et les cadres directement dans le plugin, avec une disposition 7 pouces provisoire, avant tout calcul ou branchement télémétrie. Le pilote compose et exporte sa disposition ; le JSON validé devient ensuite la disposition livrée par défaut. Pas de publication PUBLIC ni de remplacement du mur pilote.

## Périmètre du premier lot
- Affichages > Dash EM · laboratoire visuel > Personnaliser (WebView2 existante, page locale /ecran/dash-lab.html).
- Ressource embarquée uniquement en EM_DEV ; aucun nouvel appel LMU/SimHub/site, aucun nouveau service ni moteur de calcul. Tous les chiffres sont fictifs, même jeu lancé. Le plein écran reste identifié comme simulation.
- Canevas provisoire 1000 × 600, cadre indépendant, déplacement et redimensionnement à la souris ou par coordonnées, retrait réversible, réinsertion, duplication, ordre des cadres, grille 10 px, zoom du cadre sélectionné, options disponibles, aperçu pilotage. Aucun réglage de la vraie voiture.
- Cadres sans titre, redessinés à leur vraie taille : les chiffres gardent leur taille, les barres s'allongent ; sous la hauteur de base, tout réduit d'un bloc. Rapport, vitesse, leds, fenêtre de stands, trafic, pit et drapeaux grossissent encore en bloc.
- Disposition par défaut du 08/12 (clé locale `em-dash-lab-v2`) : pneus dans l'ordre de LMU (anneau dehors, température puis frein vers le centre, arrière en miroir, voiture des dégâts entre les essieux), moteur carré et secteurs côte à côte (une ligne par secteur), rotaries en ligne, batterie en haut au centre, leds retirées, rapport agrandi avec la vitesse puis les tours/min dessous, grand delta en bas au centre (masqué quand le trafic derrière s'affiche), colonne de droite : piste et météo (prévisions du serveur pour la session) tout en haut, chronos, conso et fin de course (conso moyenne, tours restants, conso du dernier tour, VE ou fuel pour finir), fenêtre de stands, fuel et VE (barres qui s'épaississent avec le cadre). Conso, rythme et Prochain arrêt disponibles mais masqués. Cadre course : tour, tours du relais et heure en piste (général retiré). Carto hybride HY en kW. Fuel, VE et moteur recopiés du jeu (barres pleine largeur avec icône, icônes eau et huile en °C).
- Enregistrement automatique + bouton explicite dans le stockage local WebView2 (lié à l'origine/port ; export JSON pour sauvegarde durable et transfert). Import validé, copier JSON, export, reset confirmé.
- Cadres : course B2, rapport Ovale Sport, vitesse Prototype, shifts EM Racing, RPM indépendant, pneus/freins/dégâts fusion visuelle, moteur compact, carburant et VE séparés, hybride A, rotaries séparés hors rapport, chronos, delta, secteurs sans jauges, conso et rythme simples, Pit Window B2, trafic avant/arrière, drapeau jaune, approche box et interventions. Stint Manager masqué, provisoire.
- État voiture : température pneu au-dessus de l'usure/gomme, température frein en dessous sans libellé FREIN, pression optionnelle désactivée. Silhouette dessinée maison. Aileron ou pneu manquant rouge clignotant (choix visuel provisoire), crevaison orange clignotant. Respect de prefers-reduced-motion. Les données de simulation ne prouvent pas la disponibilité LMU.
- Situations de test : Hypercar, trafic LMP2, jaune, entrée box, arrêt, dégâts/crevaison, pièces manquantes, qualifications. Scénarios statiques ; pas de connexion à LMU.

## Hors périmètre
Placement fenêtre native sur l'écran physique, Control Mapper, auto-ouverture, adaptation aux autres tailles, finition de chaque cadre et de leurs variantes, calculs, données temps réel, Pit Window et guidage box réel. Après validation visuelle, audit des sources et réutilisation du moteur partagé existant (docs/pit-wall-foundation.md). Ne jamais afficher une estimation comme donnée brute ni transformer un manque en zéro. Toute évolution des calculs doit faire l'objet d'une validation indépendante.

## Test et branches
Branche de test cumulative à partir de la tête #61 (36bde3b), qui intègre #60. Les modifications Dash de #62 sont reportées seules, sans les captures CI, sans écraser les branches Claude. Version 0.4.15 conservée ; ZIP DEV uniquement après CI verte. Ne pas fusionner cette PR cumulative dans main ; après consolidation reprendre les changements propres au laboratoire dans #62. Aucun changement de version ni publication.
Vérifier en CI les éditions DEV et PUBLIC, présence de la ressource DEV uniquement, accès Affichages, sauvegarde/import, déplacement et redimensionnement, retrait/restauration, duplication, changement de scénario, clignotement et aperçu. Validation réelle WebView2/SimHub à faire. Le laboratoire reste un outil de conception, pas un dash de course utilisable.

## Une disposition par catégorie (08/12)

Sélecteur « Voiture » : Hypercar hybride, Hypercar non hybride, LMP2, LMP3, GTE, LMGT3. Chaque catégorie a sa disposition enregistrée à part (`em-dash-lab-v3-<catégorie>`). Plus tard, le dash choisira la disposition d'après la catégorie de la voiture (`CarCapabilities.Classify`).

- Rotaries réglables en roulant, d'après `CarCapabilities.Allows` : TC, TC cut et BB partout ; TC slip en Hypercar, GTE et LMGT3 ; ABS en LMGT3 seulement ; carto moteur partout sauf en LMP3 ; carto hybride (kW) en Hypercar hybride. La migration de freinage (Hypercar) existe dans la liste, masquée.
- Même disposition validée pour toutes les catégories. Sans hybride, le cadre batterie disparaît. Sans VE, la barre fuel prend aussi la place de la barre VE.
- Énergie : VE en Hypercar et LMGT3, litres en LMP2, LMP3 et GTE (cadre conso et fin de course compris).

## En direct, dash par défaut (08/12)

- Affichages › « Dash EM » (version DEV) ouvre `/ecran/dash-lab.html?live=1` en plein écran sur l'écran choisi.
  La carte « Dash EM » a aussi un bouton « En direct » pour l'ouvrir dans la fenêtre du plugin.
- Les chiffres viennent de `/ecran/dash` (ce PC seulement, `src/DashFeed.cs`), demandé 10 fois par seconde :
  la dernière lecture de LMU (10 Hz) et les chiffres de course (1 Hz, calculés tant que le dash est ouvert).
- La disposition se charge selon la voiture (`CarCapabilities.Classify`, hybride si LMU donne un état du moteur
  électrique), avec la disposition de cette catégorie enregistrée dans le laboratoire sur ce PC.
- La situation suit la voiture : voie des stands ou limiteur, drapeau jaune ou bleu, qualifications.
- Une valeur que LMU ne donne pas reste « — », jamais 0. Lus en plus pour le dash : régime et régime maxi du moteur
  (mEngineRPM, mEngineMaxRPM), secteurs du tour en cours et meilleurs secteurs.
- Calculés (moyenne des 5 derniers tours) : conso par tour, tours d'autonomie, carburant ou VE pour finir et la
  fenêtre d'arrêt (fin de relais = dernier tour atteint ; arrêt anticipé = premier tour où s'arrêter n'ajoute
  pas d'arrêt). Sans moyenne, rien n'est affiché.
- Pas encore en direct : trafic devant et derrière, positionnement au box, interventions (restent dans le labo).
