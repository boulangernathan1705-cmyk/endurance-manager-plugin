# Essai consolidé cockpit 0.4.0 — PR #32

Périmètre : plugin technique, hors nouveau Race Dash (chantier séparé). Installer uniquement le ZIP de test de la PR #32 après réussite de la CI sur le dernier commit. La 0.3.0 reste une branche distincte ; pas de fusion ni de publication officielle.

## Préparation

- Fermer LMU et SimHub. Sauvegarder les réglages SimHub et les données Endurance Manager (voir tests-manuels-0.3.0.md), conserver le ZIP 0.3.0 de référence.
- Installer via Installer le plugin.cmd ; vérifier la version et le SHA affichés dans le plugin. Ne pas modifier Control Mapper ni réimporter les profils Stream Deck pour cet essai.
- Préparer un écran Windows secondaire, le volant, l'écran USB dédié si disponible, et le Stream Deck.

## Une seule installation, plusieurs vérifications

| Test | Action | Résultat attendu |
|---|---|---|
| A | Démarrer SimHub, LMU fermé, aucun rotary configuré | Pas de fenêtre spontanée ; aucune lecture joystick de ce module. Les anciens réglages et profils sont conservés. |
| B | Rotary Manager : configurer un rotary de 12 positions. Apprendre les positions une à une, les nommer, enregistrer. | Apprentissage en lecture seule, chaque entrée maintenue est confirmée ; aucun changement d'association ni sortie virtuelle. Si capture impossible, noter le format d'entrée et utiliser la propriété joystick manuellement. |
| C | Tourner le rotary à travers les 12 positions, arrêter sur chacune. | Le bon nom apparaît ; aucune position ambiguë n'est inventée. Noter les propriétés manquantes, le délai et les éventuels sauts. |
| D | Sélectionner un écran, identifier les moniteurs, choisir un coin ou Placement libre, déplacer X/Y, régler la taille, Voir sur l'écran. | Aperçu sur le bon écran pendant 5 s, sans prendre le focus, sans modifier les réglages avant Enregistrer. Tester petite résolution, échelle Windows différente. |
| E | Lancer l'afficheur rotary, tester permanent, temporaire et dashboard uniquement ; nom libre comme « Volume radio ». | Nom correct, durée respectée, mode dashboard uniquement sans fenêtre. |
| F | Configurer deux à quatre rotaries si disponibles ; afficher séparément puis regroupés. | Les sélecteurs sont indépendants. Passer de groupe à séparés en retirant d'abord l'ancienne affectation. Aucun chevauchement involontaire après placement libre. |
| G | Lancer le mur natif sur écran secondaire, puis lancer/fermer mon cockpit ; tester les actions CockpitLancer/CockpitFermer. | Aucun titre/barre Windows, pas de focus volé, aucune fenêtre dupliquée ; l'ancien mur navigateur et la tablette restent utilisables. |
| H | Cocher le démarrage automatique, fermer et relancer SimHub. | Affichages configurés relancés une seule fois. Contrôler les positions ; tester débranchement/reconnexion d'un écran secondaire hors piste. |
| I | Débrancher/rebrancher le volant hors piste, redémarrer SimHub sans tourner le rotary. | Inconnu si la source ne fournit plus un état valide. Si SimHub conserve une propriété ancienne, signaler : limitation à résoudre, pas un succès. |
| J | Sur LMU, tester TC/ABS/rotary + pouce, essuie-glaces, recharge, stands, profils et Black Box. | Commandes et valeurs comme dans la 0.3.0, aucun double appui, aucune modification Control Mapper. |
| K | Hors piste, écran USB dédié branché et configuré dans SimHub Devices, cliquer Copier le diagnostic USB SimHub. | Texte local des types/signatures ; le transmettre manuellement. Le périphérique ne change pas d'état. Les dashs USB existants restent gérés par SimHub. |

## Mesures et critères

Sur une même voiture/séance et des conditions identiques : reprendre la Mesure avancée et le benchmark PC de la 0.3.0. Comparer 0 rotary/aucune fenêtre, 1 rotary/afficheur, 4 rotaries si possible, puis mur natif contre navigateur. Noter fréquence écran (120/240 Hz si pertinent), focus du jeu, CPU/GPU, frametimes, mémoire et erreurs. Export JSON/CSV ; chercher les postes Rotary · lecture des entrées SimHub et Cockpit · fenêtres natives. Ne pas conclure sur les performances réelles à partir de la seule CI.

Transmettre le diagnostic général, l'inventaire USB, les exports et les anomalies (étape, attendu, obtenu). La compatibilité USB dédiée n'est pas livrée : ces métadonnées permettront de choisir une voie supportée sans ouvrir le périphérique en parallèle de SimHub. Les anciens dashs et overlays restent dans Dash Studio.

Validation de la 0.4.0 technique : CI verte sur code livré, A à J conformes sur le matériel disponible, aucune régression, et traitement explicite des limitations détectées. K est une collecte, pas une validation du rendu USB. Le Race Dash est hors périmètre. Ne pas fusionner vers la PR #30 ; après sa livraison, réconcilier les derniers correctifs et retarget vers main avant toute éventuelle publication.
