# Essai consolidé cockpit 0.4.0 — PR #32

Périmètre : plugin technique. Installer uniquement le ZIP de test de la PR #32 après réussite de la CI sur le dernier commit. La 0.3.0 reste une branche distincte ; pas de fusion ni de publication officielle.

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

Validation de la 0.4.0 technique : CI verte sur code livré, A à J conformes sur le matériel disponible, aucune régression, et traitement explicite des limitations détectées. K est une collecte, pas une validation du rendu USB. Ne pas fusionner vers la PR #30 ; après sa livraison, réconcilier les derniers correctifs et retarget vers main avant toute éventuelle publication.


## Compatibilité SimHub 9.13.9 (30/11/2026) — Pit Wall V6

- Installer le ZIP de la PR #38 correspondant au dernier SHA validé. La version reste 0.4.0.
- Avec les vraies DLL de SimHub 9.13.9, compiler avec `-p:UseSimHubFacade=false` et le chemin SimHub réel ; ApiCheck et la CI ne prouvent pas à eux seuls la compatibilité runtime.
- Toyota/Peugeot (LMH), BMW (LMDh) et GT3 : comparer charge batterie, VE et réglages natifs ; vérifier zéro, valeurs manquantes et absence de batterie sur non-hybride. Aucun changement de lecture mémoire, de recharge, de commande ou du contrat réseau.
- Ouvrir le mur local et, en piste, copier le diagnostic (page Diagnostic) ; le rapport de développement existant, uniquement s'il est activé, journalise aussi les sondes toutes les 10 s environ. Les valeurs restent des observations ; propriété absente/illisible = null, jamais un zéro inventé. Aucun appel supplémentaire au jeu.
- Comparer les valeurs avec et sans « Use micro sectors » dans les paramètres SimHub, sur mêmes voiture/circuit/session. Vérifier même voiture cible, position et signe avant de comparer les écarts : le relatif piste EM et le classement SimHub peuvent désigner des voitures différentes. Inclure trafic multiclasse, passage de ligne, retardataires, entrées/sorties des stands. Les noms de propriétés tracker sont des sondes candidates ; vérifier leur existence et leur unité dans SimHub, aucune substitution automatique.
- Vérifier les actions du Stream Deck (carburant, phares, essuie-glaces, stands), Control Mapper et rotaries sans réimporter les profils. Vérifier les horaires et la reprise après déconnexion. L'heure JavaScript SimHub n'est pas utilisée par ces chemins.
- Les propriétés externes et variantes Dash Studio ne sont pas utilisées : SDK installé à étudier séparément ; aucun Race Dash ajouté.


## Régression démarrage 0.4.6
Tester un profil SimHub neuf et une mise à jour 0.4.5 avec ancien mur : guide web/WPF, catalogue Dash Studio (Bandeau, Colonne, Black box uniquement côté plugin), sauvegarde du mur d'origine, autre dash personnalisé intact, deux redémarrages. Lancer le mur par bouton, mode manuel, démarrage SimHub, entrée en piste, tablette ; vérifier fermeture et réarmement, écran absent, WebView2 absent (ouvrir le même mur dans le navigateur sur demande). Vérifier que le site n'est pas nécessaire au mur pilote, que les commandes existantes/choix conserver ne déclenchent aucune écriture non demandée, que les rétroviseurs, pit menu, profils, Stream Deck, rotaries et partage restent opérationnels. Tester avec LMU fermé et en piste. Les tests Replay ne remplacent pas ce contrôle réel Windows/SimHub.
