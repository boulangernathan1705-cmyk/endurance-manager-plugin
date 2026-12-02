# Pit Wall Foundation — 01/12/2026

## Référence et périmètre
- Stable : main reste inchangée. Référence de développement : PR #41, branche feature/mur-pilote-v8, état V9.1 épinglé à 8ac1f0055ed35757ba94db8b0ed19c29d8af65c9 avant ce chantier. Les parents #32 / #38 / #39 / #40 font partie de cette référence. #37 est obsolète.
- Continuer dans #41, sans ouvrir une nouvelle chaîne ni fusionner main. Avant une consolidation de publication, vérifier les diffs cumulés, la CI, les ZIP et les branches parents, puis accord pilote. Ne pas supprimer les branches tant que leurs acquis ne sont pas préservés.
- Mur équipages : site PR #950 séparée, aucune modification visuelle, aucune baisse de fréquence, aucun changement de relais ou contrat. Un benchmark réel doit précéder sa mise en production.
- Aucun changement graphique V9.1 dans ce lot. Cadres 1920 × 1080 fixes, taille des textes et placement validés conservés. Le mur pilote reste autonome, pour la lecture instantanée ; le mur équipages sert à observer et analyser.

## Contrat des données (état des sources dans le code)
| Donnée | Source / chemin | Unité | Cadence locale | État / indisponibilité |
| --- | --- | --- | --- | --- |
| Classement, écarts, chronos | mémoire scoring → LiveShare.Build → LocalRoom → Wall.Make | s / tours | vue ~1 Hz, lecture navigateur 2 Hz | calcul existant, préserver les écarts par classe, pas de zéro inventé |
| Trafic | LiveShare.LocalTraffic, distance absolue du scoring | m, ET en s | 10 Hz | interpolation commune V9.1, périmé après 1,5 s ; validation multijoueur requise |
| Pneus pilote | LiveShare.Local → wallTyreTemps, BlackBoxPages.TyreTemperature ; Wall.Make fallback même formule | °C, usure restante % | vue ~1 Hz | code partagé vérifié, comparaison en jeu requise |
| Freins | wallBrakeTemps / roue mémoire | °C | vue ~1 Hz | source LMU, valeur absente reste absente |
| Gommes | télémétrie roue / scoring, GameCompound et Compounds | type par roue | vue ~1 Hz | disponibilité des adversaires à confirmer en ligne |
| Relatif | Plugin → BlackBoxPages.WallRelative | écart affiché par Black Box | vue ~1 Hz | même source, les enregistrements existants ne garantissent pas toutes ses propriétés |
| Réglages | BlackBoxPages.Settings, moteur de commandes existant | selon réglage, kW pour recharge si confirmé | vue ~1 Hz | ne pas inventer de valeur ; capacités LMH/LMDh/GT3 distinctes |
| Menu des stands | Menu.Items (LMU), Course.View.EstimateTotal | choix, s | vue ~1 Hz, lecture menu ~2 s | estimateur du jeu/calcul existant, manque possible au replay |
| Dégâts / limites | Wall.Make : me.dents, me.limits, wallLevels | zones / points | vue ~1 Hz | zones visuelles et adversaires non confirmés ; inconnue ≠ zéro |
| Carburant / VE | mémoire LMU → Computed / Course / Wall | L / %, par tour | vue ~1 Hz | ne pas confondre VE et batterie, préserver zéro valide |
| Batterie | lecture LMU et secours SimHub de #39 | % | selon source | vérifier provenance et cohérence en vrai SimHub |
| Entrées | LocalTraffic inputs et Wall.Inputs | %, km/h, rapport | 10 Hz | source LMU, pas de valeur simulée dans le produit |
| Drapeaux jaunes | LocalTraffic.sectors, underYellow, flag véhicule ; watch/standings comme piste d'audit | état/secteur | 10 Hz pour flux local | position d'incident estimée, pas de localisation officielle validée |
| Voie des stands | transitions inPits, pitSpan V9.1 ; watch/trackmap à examiner | m projetés | 10 Hz | deux observations concordantes par borne ; inconnue : pas de bande. Ce n'est pas la longueur physique officielle |

Source détaillée : [api-lmu.md](api-lmu.md), [mur-des-stands.md](mur-des-stands.md), code aux chemins ci-dessus. Toute nouvelle donnée : identifier le champ, unité, cadence, source primaire et secours, fraîcheur, valeur manquante, preuve et test avant d'ajouter un cadre. Réutiliser les moteurs existants plutôt que dupliquer les calculs.

## Laboratoire de rejeu visuel
Le code de production ne change pas. Le mode opt-in du projet tests/Replay exporte un extrait borné (5–60 secondes, maximum 1200 lectures), avec les vraies sorties Wall et LocalTraffic. La vue est sérialisée immédiatement toutes les dix lectures ; le trafic à chaque lecture. L'extrait commence à la première vue live à partir du décalage demandé. Le script Chromium sert le vrai src/mur/index.html et répond aux routes /vue et /traffic au rythme de l'enregistrement. Le navigateur n'accède à aucun site réel. Les tests synthétiques du mur restent en place.

Commandes depuis le dépôt GitHub dans un environnement de développement (pas les anciennes copies PC) :

    REPLAY_OUT=/tmp/em-replay dotnet run --project tests/Replay -c Release -- mur-replay <fixture.json-ou-enregistrement.emrec> 0 20
    NODE_PATH=<outils>/node_modules node tests/mur-replay.mjs /tmp/em-replay/mur-replay.json /tmp/em-visuel

Ajouter --show au second appel pour voir le vrai écran pendant le rejeu (nécessite un environnement graphique). Sur Windows choisir -f net48 ou -f net8.0 et renseigner REPLAY_OUT selon le shell. Les enregistrements privés restent locaux ; la CI utilise une fixture déjà présente et ne publie que captures et mesures, pas l'export brut. Les fixtures sont des séances réelles reconstituées avec trafic synthétique ; un .emrec garde les champs réellement enregistrés mais ne recrée pas toutes les réponses asynchrones SimHub/WS/Black Box. Ne pas présenter ces champs manquants comme des erreurs de production ou comme des données validées.

## Mesures et critères
- CI : images début/fin, erreurs JS, voitures rendues, intervalles requestAnimationFrame (p50/p95/p99/max, FPS indicatifs, >33/50 ms), long tasks, intervalles polling vue et trafic. Aucune promesse de 60 FPS à partir d'une machine CI partagée.
- Réel : même PC, même circuit, même session, mêmes réglages graphiques et mêmes fenêtres. Comparer mur fermé/ouvert local puis équipages, au moins 3 répétitions de 2 minutes et une session longue ; relever FPS et 1% lows LMU, CPU/mémoire SimHub et navigateur, cadence et latence du flux, p95/p99 du rendu. Utiliser les outils existants de benchmark et mesure avancée, ne pas ajouter de service ou secret.
- Scénarios obligatoires avant publication : essais, qualifs, course multicatégorie, dépassements, passage ligne, stands entrée/arrêt/sortie, drapeau jaune, perte/reprise du flux, pneus/dégâts, changement séance/pilote. Séparer preuve réelle, fixture reconstituée et simulation d'interface.
- Acceptation : aucun recul fonctionnel ou de lisibilité, données inconnues affichées comme telles, absence d'erreur, charge et saccades pas pires que la référence mesurée. Cible 60 FPS sur écran 60 Hz ; seuils quantifiés à fixer après baseline PC, pas avant.

## Reste à faire
1. CI de #41 verte, puis essai du ZIP V9.1 + foundation sur LMU/SimHub.
2. Enregistrer des extraits de chaque scénario manquant et conserver des résultats comparables. Mesurer les deux murs en conditions réelles.
3. Auditer drapeaux et géométrie des stands en lecture seule : vérifier type/coordonnées de watch/trackmap, distance dans le tour, flags exacts ; aucune source officielle présumée. Ne pas changer le rendu avant preuve.
4. Consolider la chaîne des branches vers une seule PR de publication sur main lorsque les essais sont terminés ; pas de fusion automatique. Ne pas rouvrir de refonte graphique.

## Ajustements pilote du 01/12/2026

Badges PIT/SORTIE/GARAGE orange après le pilote ; gommes 2×2 dans le classement et menu d'arrêt. Le mur conserve indépendamment watch/standings et LiveStandings, priorité à la valeur présente et valide, secours scoring déjà lu (niveau du réservoir dont le type doit être confirmé, infobulle explicite ; zéro scoring seul non interprété). Les suspensions utilisent la réponse getVehicleCondition déjà interrogée, seulement si reçue depuis moins de 12 s, valeurs 0–1 ; gris si absentes, seuils couleur visuels non officiels. Aucun nouveau polling ni modification du flux équipage. Validation réelle de la disponibilité et des unités nécessaire.

### Secteurs du trafic (01/12/2026)
Bande S1/S2/S3 aux teintes sobres, secteur actuel mis en évidence (code scoring mSector 1/2/0 selon la convention ISI ; à confirmer en LMU). Géométrie issue des secteurs chronométrés et du profil du meilleur tour, affinée par au moins deux transitions concordantes observées hors stands ; reste estimée. Aucune division en tiers si limites indisponibles. Le badge secteur fonctionne indépendamment du profil ; aucune nouvelle requête, pas de changement du flux équipage. Drapeaux jaunes et préalerte gardés distincts. Tests de bouclage, géométrie inégale, absence et code secteur.

### Retouches de lisibilité et trafic par catégorie (01/12/2026)
Colonne VE ou CARBURANT selon le filtre ; NIVEAU et indication individuelle en multicatégorie. Chiffres sans jauge, gommes 2×2 agrandies, électronique et prochain arrêt agrandis, silhouette segmentée et quatre repères de suspension séparés. Trafic par bandes fixes HYPER/LMP2/LMP3/GTE/GT3 (ordre nominal, autres ensuite) : notre voiture suit sa catégorie, chevauchements compactés dans leur bande. La voie des stands n'est plus assimilée au dernier box : attente de deux sorties concordantes, entrée API si cohérente ou entrée observée, puis géométrie verrouillée pour ce circuit tant que la page reste ouverte. Position relative se déplace avec le pilote, mais les mètres absolus ne changent plus. Sortie estimée, validation en jeu nécessaire. Aucun changement de source, de cadence, de cadre ou de contrat site.

### Relatif rapide (01/12/2026)
Le relatif du mur reprend le calcul Black Box à chaque nouvelle trame scoring (~5 Hz), publié dans le flux local /traffic déjà interrogé toutes les 100 ms. Le rendu du classement et la cadence de /vue restent inchangés. Un instantané rapide frais est prioritaire sur les vues lentes ; retour à la vue lente en cas d'absence du champ ou de perte de flux. Pas d'interpolation de valeurs d'écart ni de requête LMU supplémentaire. Test navigateur de la priorité et du changement de valeur sans mise à jour de /vue. Mesure réelle de latence en piste à confirmer.

### Lecture en piste et électronique (01/12/2026)
- Marqueurs carrés : position de classe (`Pos` du classement), cyan pour le pilote ; distance sous les voitures de sa catégorie. Les autres catégories restent visibles sous forme de petits cercles colorés sur une ligne supérieure, sans distance ni position, sauf le P1 de la catégorie nominalement la plus rapide si elle n'est pas celle du pilote. Le P1 de notre classe reste un carré. En cas de chevauchement de carrés, décalage visuel uniquement, sans changement de la position longitudinale. Voie des stands et drapeaux conservés.
- Pictogramme des dégâts redessiné d'après la capture du HUD LMU de Nathan (validé le 01/12) : roues, étriers, suspensions en chevron « > < », contour en traits fins découpé en huit zones, aileron. Dessin à la main, aucun asset du jeu.
- Bandeau électronique inférieur abandonné à la demande du pilote : retour au cadre à droite, avec groupes d'origine. Prochain arrêt sans défilement, test de visibilité des lignes avec la fixture. Cadre fixe 1920 × 1080, aucune nouvelle requête. Validation des menus réels et de la lisibilité dans LMU encore requise.

### Animation de sortie (02/12/2026)
Le drapeau LMU `inPits` s'arrête à la ligne du limiteur, avant la fin de la bretelle. Après une transition réellement observée et cohérente avec cette ligne, le marqueur continue à suivre la courbe existante jusqu'à sa jonction avec la piste (y compris les autres catégories, au niveau de leur ligne normale). La position longitudinale, l'entrée, les bornes, la sauvegarde de la géométrie et les données de stands ne changent pas. Une voiture n'ayant pas quitté les stands ne suit jamais cette animation ; géométrie provisoire ou transition incohérente : aucun prolongement. Test navigateur de la courbe, du bouclage, de l'absence de faux positifs ; validation LMU réelle nécessaire.


02/12/2026 : animation indépendante de la géométrie des stands, via mPitState scoring + inPits et interpolation spatiale sur la courbe existante. Pas de modification des bornes confirmées. Ronds intercatégories 20 px, leader 26 px. Tests synthétiques : entrée/sortie, demande de stand sans entrée, passage normal, différentes longueurs, bouclage et tracé provisoire. À confirmer sur des données de piste réelles.
