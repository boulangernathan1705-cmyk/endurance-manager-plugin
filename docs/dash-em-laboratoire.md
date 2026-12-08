# Dash EM — laboratoire visuel (07/12/2026)

Décision Nathan : travailler le visuel et les cadres directement dans le plugin, avec une disposition 7 pouces provisoire, avant tout calcul ou branchement télémétrie. Le pilote compose et exporte sa disposition ; le JSON validé devient ensuite la disposition livrée par défaut. Pas de publication PUBLIC ni de remplacement du mur pilote.

## Périmètre du premier lot
- Affichages > Dash EM · laboratoire visuel > Personnaliser (WebView2 existante, page locale /ecran/dash-lab.html).
- Ressource embarquée uniquement en EM_DEV ; aucun nouvel appel LMU/SimHub/site, aucun nouveau service ni moteur de calcul. Tous les chiffres sont fictifs, même jeu lancé. Le plein écran reste identifié comme simulation.
- Canevas provisoire 1000 × 600, cadre indépendant, déplacement et redimensionnement à la souris ou par coordonnées, retrait réversible, réinsertion, duplication, ordre des cadres, grille 10 px, zoom du cadre sélectionné, options disponibles, aperçu pilotage. Aucun réglage de la vraie voiture.
- Cadres sans titre, redessinés à leur vraie taille : les chiffres gardent leur taille, les barres s'allongent ; sous la hauteur de base, tout réduit d'un bloc. Rapport, vitesse, leds, fenêtre de stands, trafic, pit et drapeaux grossissent encore en bloc.
- Disposition par défaut du 08/12 (clé locale `em-dash-lab-v2`) : pneus dans l'ordre de LMU (anneau dehors, température puis frein vers le centre, arrière en miroir, voiture des dégâts entre les essieux), moteur carré et delta côte à côte, rotaries en ligne, batterie en haut au centre, leds retirées, rapport agrandi avec la vitesse puis les tours/min dessous, secteurs avec deltas (masqués quand le trafic derrière s'affiche).
- Enregistrement automatique + bouton explicite dans le stockage local WebView2 (lié à l'origine/port ; export JSON pour sauvegarde durable et transfert). Import validé, copier JSON, export, reset confirmé.
- Cadres : course B2, rapport Ovale Sport, vitesse Prototype, shifts EM Racing, RPM indépendant, pneus/freins/dégâts fusion visuelle, moteur compact, carburant et VE séparés, hybride A, rotaries séparés hors rapport, chronos, delta, secteurs sans jauges, conso et rythme simples, Pit Window B2, trafic avant/arrière, drapeau jaune, approche box et interventions. Stint Manager masqué, provisoire.
- État voiture : température pneu au-dessus de l'usure/gomme, température frein en dessous sans libellé FREIN, pression optionnelle désactivée. Silhouette dessinée maison. Aileron ou pneu manquant rouge clignotant (choix visuel provisoire), crevaison orange clignotant. Respect de prefers-reduced-motion. Les données de simulation ne prouvent pas la disponibilité LMU.
- Situations de test : Hypercar, trafic LMP2, jaune, entrée box, arrêt, dégâts/crevaison, pièces manquantes, qualifications. Scénarios statiques ; pas de connexion à LMU.

## Hors périmètre
Placement fenêtre native sur l'écran physique, Control Mapper, auto-ouverture, adaptation aux autres tailles, finition de chaque cadre et de leurs variantes, calculs, données temps réel, Pit Window et guidage box réel. Après validation visuelle, audit des sources et réutilisation du moteur partagé existant (docs/pit-wall-foundation.md). Ne jamais afficher une estimation comme donnée brute ni transformer un manque en zéro. Toute évolution des calculs doit faire l'objet d'une validation indépendante.

## Test et branches
Branche de test cumulative à partir de la tête #61 (36bde3b), qui intègre #60. Les modifications Dash de #62 sont reportées seules, sans les captures CI, sans écraser les branches Claude. Version 0.4.15 conservée ; ZIP DEV uniquement après CI verte. Ne pas fusionner cette PR cumulative dans main ; après consolidation reprendre les changements propres au laboratoire dans #62. Aucun changement de version ni publication.
Vérifier en CI les éditions DEV et PUBLIC, présence de la ressource DEV uniquement, accès Affichages, sauvegarde/import, déplacement et redimensionnement, retrait/restauration, duplication, changement de scénario, clignotement et aperçu. Validation réelle WebView2/SimHub à faire. Le laboratoire reste un outil de conception, pas un dash de course utilisable.
