# Race Dash V4.8 — consolidation (plugin 0.4.0)

Base : branche `feature/race-dash-v461-test` (PR #34) au commit « Race Dash: integrate approved CELL V4 hybrid gauge »
(29/11/2026, 23 h 28). Aucun nouveau design : mêmes blocs, mêmes couleurs ; seule la batterie change (barre pleine).

## Audit complémentaire : causes confirmées

| Problème en jeu | Cause trouvée | Correction |
| --- | --- | --- |
| Rotary visible seulement en tournant, ~0,5 s | `RotaryManager.Observe` passait la position à « inconnue » dès qu'aucune entrée n'était active. Un rotary à impulsions ne tient son bouton que quelques dizaines de ms, un rotary permanent passe un instant entre deux contacts. Le HTML cachait alors le bloc (`hasRot` = une position connue) et agrandissait les pneus. | Zéro ou plusieurs entrées actives = **dernière position gardée**. Seule une vraie déconnexion (propriétés SimHub disparues plus d'1 s) ou une nouvelle configuration rend la position inconnue. Le bloc dépend du nombre de rotaries **configurés**. |
| Rotary toujours inconnu sur un rotary appris en partie | `RotaryInputs.Tick` exigeait une entrée sur **toutes** les positions. | Seules les positions apprises sont lues. |
| Expiration après 500 ms | `RotaryInputs.View` effaçait la position si SimHub n'avait pas rappelé `DataUpdate` depuis 500 ms. | 5 s (SimHub figé), plus de clignotement. |
| Numéro de position vide | `e.ps.textContent=''` dans le HTML. | « P3/12 », ou « ?/12 » si inconnue. |
| Surlignage 1,6 s, un seul rotary | `rotUntil` global. | 2,5 s, un par rotary ; seul le surlignage est temporaire. |
| Toyota : bloc hybride / carto qui disparaissent, centre qui saute | `hybrid = MotorState > 0` à chaque trame ; la carte était mise à 0 hors hybride ; `MapText` rendait « — » à état 0 ; `hasMap` dépendait de la valeur. Toute la colonne centrale passait de 162 à 72 px. | `CarCapabilities` : la voiture (catégorie, hybride, plages électroniques) est apprise et gardée pour la séance. Hybride = modèle connu (GR010, 499P, 9X8, Tipo6, toutes les LMDh) ou état moteur déjà vu. Une valeur absente affiche « — », la case reste. |
| LMH non hybrides | Rien ne les distinguait. | Glickenhaus 007, Vanwall, Valkyrie : jamais de batterie d'après la catégorie seule. |
| kW différents entre modules | Race Dash (HTML), `RaceDashFeed.MapText` et `Telemetry.Cartography` (Black Box, Stream Deck) avaient chacun leur règle ; BMW affichait « 3 » au lieu de 30 kW quand l'état moteur valait 0. | Une seule règle `CarIdentity.MapKw` (LMH 0..10 × 20 kW, LMDh 0..5 × 10 kW), envoyée au dash en texte (`mapText`). |
| Chrono du tour précédent repris | Au passage de ligne, `mLastLapTime` pas encore mis à jour était pris pour le nouveau tour (garde seulement pour un tour invalide). | Temps officiel seulement si LMU a écrit une nouvelle valeur ; sinon temps mesuré « ≈ » remplacé par l'officiel dès qu'il arrive (10 s max), meilleur tour mis à jour à ce moment-là. |
| Nouveau tour marqué invalide | Le drapeau invalide du tour fini peut rester un instant après la ligne. | Ignoré pendant 1,5 s après la ligne si le tour précédent était invalide. |
| Meilleur tour perdu au garage | `Clear()` remettait la clé de séance à zéro. | L'état de la séance est gardé ; une nouvelle séance le remet à zéro. |
| Résumé de tour sans consommation pour un tour invalide | Le résumé détaillé était sauté dès que le chrono le marquait invalide. | Un seul résumé : temps du chrono, écart seulement pour un tour officiel valide, consommation ajoutée quand l'enregistreur la donne ; mis à jour sans relancer les 5 s. |
| Géométrie qui saute à chaque perte de télémétrie | `accept(null)` vidait la voiture et les rotaries. | La disposition (voiture, rotaries configurés) est gardée, les valeurs passent à « — ». |
| Préférence LED perdue | `localStorage` dépend du port du serveur local (8686 à 8690). | Enregistrée aussi dans les réglages du plugin (`RaceDashLeds`). |

Sens de `MotorState` (mémoire LMU, champ `mElectricBoostMotorState`) : 0 indisponible, 1 inactif, 2 propulsion
(décharge), 3 régénération (recharge). Le code l'utilisait déjà dans ce sens ; pas d'inversion.

## Batterie

Barre pleine continue, sans cellules : pourcentage à gauche, barre au centre, kW du réglage à droite, aucun « Carto ».
Décharge bleue (flèches vers la gauche), recharge verte (vers la droite), repos gris clair sans flèche, indisponible
hachuré avec contour pointillé et « — ». Remplissage = charge réelle ; flèches seulement dans la partie pleine.
Anti-clignotement : un nouvel état s'affiche après 250 ms ; l'état indisponible s'affiche tout de suite.

## Performances

- Écritures DOM : comparaison élément par élément (texte, style, classe) ; plus de réécriture identique à 10 Hz.
- LEDs coupées : plus aucun calcul de LED à 30 Hz.
- JSON des trames écrit une seule fois par trame, quel que soit le nombre de lectures.
- Flèches animées à 20 images/s (au lieu de 60).
- Mesure avancée : lignes « Race Dash · trame / rapide » séparées.
- Benchmark navigateur : `node tests/race-dash-bench.mjs --avant <ancien.html>` (même flux pour les deux versions,
  lancé dans la CI de chaque PR contre la base de la PR, indicatif).

## Tests

- `tests/Replay` : rotary à impulsions, à contact permanent, 12 positions, déconnexion, démarrage, rotary appris en
  partie, fenêtre temporaire ; Toyota (relevé réel du 29/11), BMW, GT3, GTE, LMP2, LMP3, LMH thermique ; kW partagés ;
  chrono officiel en retard, valide/invalide/valide, stands, changement de séance, garage.
- `tests/race-dash-navigateur.mjs` : géométrie identique (rotary inconnu, valeurs manquantes, état moteur 0, perte de
  télémétrie), 0 à 4 rotaries, surlignage 2,5 s, batterie 0/25/50/75/100 %, couleurs et flèches, anti-clignotement,
  GT3 sans Carto, résumé ≈ puis officiel, préférence LED, toutes les voitures × tous les scénarios de démo.
- Démo : 8 voitures, 21 scénarios (pertes intermittentes, valeurs manquantes au hasard, temps officiel en retard,
  rotary inconnu/déconnecté/12 positions, 0 à 4 rotaries…). Jamais envoyée au plugin ni au site.

## Limites connues

- Détection d'une vraie déconnexion du volant : seulement si SimHub retire les propriétés d'entrée. Si SimHub les
  laisse à « false », la dernière position reste affichée.
- La table des modèles hybrides couvre les noms LMU connus ; un nouveau modèle inconnu devient hybride dès que son
  état moteur est vu.
- `Voiture.Reglages.Regen` (Stream Deck) reste la puissance instantanée lue en mémoire, inchangée.
- Aucun essai en jeu de cette version : à valider sur le PC.
