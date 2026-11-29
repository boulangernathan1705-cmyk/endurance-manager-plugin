# Race Dash EM 0.4.0 — audit, matrice et conception

29/11/2026. Chantier isolé de la 0.3.0 et du reste de la 0.4.0 (PR #32). Aucune ligne du plugin n'est modifiée ici :
ce document, la maquette `maquettes/race-dash/index.html` et ses captures. À valider par Nathan avant tout code.

Sources réellement lues :
- **NeoSuperDash 1.6.1.3** installé sur le PC de Nathan (`SimHub\DashTemplates\LMU NeoSuperDash`, métadonnées
  `DashboardVersion 1.6.1.3`, identique au ZIP transmis) : les 14 `.djson` (7 écrans du dash principal, 13 widgets),
  `LMU-Superdash_extension.js` (2 054 lignes, 130 fonctions) et `LMU-Superdash_leaderboard.js` (336 lignes). Lecture
  pour comprendre ; rien n'est copié (ni code, ni image, ni police : les polices Druk du dash sont des versions *Trial*).
- **Comparateur_Race_Dash_v2.html** (ChatGPT, maquettes D « Constructeur épuré », E « Factory symétrique », F
  « Énergie en bandeau », SVG statiques 1280 × 750).
- Le dépôt (branche `feature/cockpit-0.4.0-sur-0.3.0`, dernier commit `c0872c1`) : `Live.cs`, `Telemetry.cs`,
  `Course.cs`, `Plugin.cs`, `GameApi.cs`, `Standings.cs`, `Displays/`, `RotaryManager.cs`, docs listées par Nathan.

Légende fiabilité : **A** vérifié en piste chez Nathan · **B** lu dans le code/structure, cohérent, non revérifié en
piste · **C** hypothèse à vérifier avant d'afficher.

---

## 1. Ce que fait vraiment le NeoSuperDash

### 1.1 Écrans et calques

| Écran | Rôle | Déclenchement réel |
|---|---|---|
| Ignition Off | Écran noir « contact coupé » | Calque superposé tant que `EngineIgnitionOn` = 0 |
| Welcome | Circuit (nom, GP, lieu), voiture (classe, moteur, rapports, régime max), photo, tours estimés, temp. piste, contrôle des versions SimHub/dash | Calque superposé tant que l'état multi-relais LMU n'est pas `DRIVING` (sauf replay) |
| Main | Écran de pilotage | Écran en jeu n° 1 |
| Garage | Carburant (maintenant/max, conso, tours, temps, besoin jusqu'à l'arrivée, à remettre), VE (menu, restant, conso, besoin, à remettre), ratio carburant (menu, dernier tour, 5 tours), temps restant/tours/arrêts restants/arrêt prévu, réparation (temps), pneus avant/après arrêt (gomme, pression), état carrosserie (8 zones + aileron) | Écran en jeu n° 2 (boutons tactiles ou rôle SimHub « écran suivant ») |
| Weather | Météo actuelle (ciel, temp., humidité, risque de pluie, vent), piste (temp., humidité %, adhérence), 5 nœuds de prévision (départ, 25/50/75 %, arrivée) avec ruban d'avancement | Écran en jeu n° 3 |
| Foreground | Calque au-dessus de Main : drapeaux, limiteur, départ, alertes centrales | Toujours, priorité visuelle |
| Background | Fond, ruban supérieur, page marker | Toujours |

### 1.2 Écran Main, zone par zone (1280 × 750)

- **Centre (x 490–790)** : vitesse (haut), rapport géant dans un bloc qui change de couleur avec le régime (vert/jaune/orange
  /rouge à 93/95/97/100 % du régime de passage **du rapport engagé**), régime en bas ; rapport turquoise au stand, rouge
  en marche arrière, or au dernier rapport. Pédales en barres verticales de part et d'autre de la vitesse (frein et
  embrayage à gauche, accélérateur à droite). Moteur coupé sur hybride : le régime est remplacé par la puissance de
  recharge.
- **Ruban supérieur (y 0–95)** : 4 pages + calques : 1) jauge ERS (charge batterie en chevrons, couleur selon charge,
  carto moteur électrique segmentée, consigne REGEN et puissance instantanée ±kW), 2) traces pédales/volant/TC/ABS,
  3) glisse longitudinale des 4 roues, 4) météo prévue. En haut à gauche : meilleur tour personnel ou écart au leader de
  classe ; en haut à droite : météo actuelle, mini ERS ou écart à la voiture devant.
- **Haut gauche (y 100–230)** : mini classement (5 lignes, position en classe, classe, nom, écart, meilleur/dernier tour,
  pénalité DT/SG, places gagnées/perdues).
- **Électronique (y 230–320)** : ABS (GT3 seulement), TC, TC Cut, TC Slip ; fond qui s'allume quand TC ou ABS agit.
- **Bas gauche (y 320–750)**, widget à 2 pages : *Car* (voiture de dessus, 4 pneus en 3 bandes de température dont la
  hauteur suit l'usure, disques de frein colorés, pressions, usure, temp. eau/huile, temp. piste et humidité, répartition
  de freinage avec jauge 40–60, migration, anti-roulis AV/AR, pression de freinage, dégâts aéro et suspension, glisse par
  roue) ou *Pit* (arrêts restants, durée d'arrêt prévue, carburant et VE à remettre, ratio dernier tour/5 tours).
- **Haut droit** : delta au meilleur tour (deux jauges + texte), nom du virage (« Chicane Dunlop (T2) »).
- **Droite** : tour estimé, en cours, dernier ; 3 secteurs (delta par secteur, persistant jusqu'au tour suivant) ;
  tours/tours restants/temps restant/heure ; carburant et VE (jauge %, tours restants, temps restant, besoin jusqu'à
  l'arrivée, valeur actuelle).
- **Bas centre** : temps de réparation et estimation d'arrêt si dégâts.

### 1.3 Comportements automatiques (le cœur ergonomique)

1. **Fenêtres de changement** (1,25 s) au-dessus du widget gauche à chaque changement de : TC, TC Cut, TC Slip, ABS,
   répartition, migration, anti-roulis, carto moteur, essuie-glaces, phares, et de chaque ligne du menu des stands
   (carburant, VE, ratio, pneus, aileron, calandre, écopes de freins, freins, réparation, stop & go). C'est le système de
   « notifications de rotary » que Nathan demande, déjà généralisé à tout réglage.
2. **Le widget gauche passe sur la page Pit** à la demande d'arrêt (état stand `REQUEST`) ou quand il reste ≤ 2 tours de
   carburant/VE.
3. **Le ruban supérieur change seul** : glisse affichée 3 s dès qu'une roue dépasse le seuil (0,5) ; jauge lift & coast
   par-dessus quand le jeu la demande ; mini ERS en haut à droite au stand ou sous 30 % de batterie ; écart à la voiture
   devant quand il passe sous 3 s.
4. **Assombrissement automatique** (opacité 20 %) quand les phares sont allumés plus d'1 s (nuit).
5. **Alertes** : drapeau bleu (clignotant), jaune dans **mon** secteur, FCY (déduit de 3 secteurs jaunes), limiteur
   (vert si engagé sous 60 km/h, rouge clignotant au-dessus ou sans limiteur dans la voie), feu vert, 2 s après la sortie
   des stands, damier au nouveau tour et à l'arrivée, meilleur tour (bandeau qui clignote), DT/SG avec temps, DSQ/DNF,
   limites de piste (jauge segmentée), carte de réinsertion quand jaune dans mon secteur et vitesse < 100 km/h, alerte
   carburant ≤ 3 tours (≤ 2 : clignote), pré-départ (jauge de position sur le tour de formation).
6. **Contrôles** : 4 zones tactiles (actions A/B/C/D, écran suivant/précédent), rôles SimHub d'écran.

### 1.4 Formules relevées (pour comprendre, pas pour recopier)

- Tours restants « avec arrêts » : `ceil((temps restant − arrêts prévus × durée d'arrêt) / temps au tour)`, temps au tour
  = max(meilleur, moyenne des 10 derniers), durée d'arrêt = traversée de la voie (table codée en dur pour 22 circuits) +
  remplissage (débits fixes 2,5 %/s VE et 4 L/s), compteur d'arrêts décrémenté à chaque arrêt.
- Température pneu affichée : `0,34 × carcasse + 0,22 × (couche intérieure gauche + milieu + droite)`, couleur bleu/vert/
  rouge de 20 °C à l'idéale de la gomme puis idéale + 15 °C. Seuils freins codés par classe (850 °C Hyper/LMP2, 750 °C).
- Delta secteurs : temps de secteur du tour courant − meilleur secteur ; pendant le secteur, delta du jeu corrigé des
  secteurs déjà faits.
- Détection des capacités **par nom de classe et liste de voitures** (« Hyper » sauf Vanwall, Glickenhaus, Valkyrie =
  hybride ; VE = GT3 ou Hyper ; ABS = GT3).

### 1.5 Dépendances externes

| Dépendance | Rôle | Remplaçable par nos données |
|---|---|---|
| NeoRed `LMU_NeoRedPlugin` 1.6.1.2 | Menu des stands, énergie/carburant calculés, régime de passage par rapport, météo par nœud, noms de virages, réglages VM_*, état de la voiture | Oui : `Course.cs` publie déjà les mêmes noms (`Convertir un dash NeoRed.ps1`) |
| Viper `CalcLngWheelSlip` 1.5.2.0 | Glisse longitudinale des 4 roues | Oui : `Wheel.Slip` (rayon de roulement mesuré en ligne droite) |
| DonutzModeSwitcher (optionnel) | Affiche le mode d'un sélecteur | Oui : notre Rotary Manager |
| GitHub raw (Haagel-FR) | Vérifie la version du dash en ligne | Inutile : pas d'appel réseau dans notre dash |
| Polices Druk *Trial*, images | Rendu | Police libre (Barlow, OFL) embarquée, dessins vectoriels originaux |

---

## 2. Critique de l'audit ChatGPT et oublis

Ce qui est juste dans `race-dash-inventaire-neosuperdash.md` : les écrans, les zones, les deux DLL, l'interdiction de
copier, la nécessité d'une matrice. Ce qui manque ou est à corriger :

1. **Le mécanisme central des fenêtres de changement** (§1.3-1) n'est pas identifié comme tel : c'est lui qui rend le
   dash utilisable en course, pas la seule densité.
2. **Les bascules automatiques** (page Pit, glisse, ERS mini, écart devant, lift & coast, assombrissement) ne sont pas
   listées ; sans elles, on perd la moitié de la valeur.
3. **Troisième dépendance** (DonutzModeSwitcher) et **appel réseau** de contrôle de version : absents de l'audit.
4. **Détection par classe et par nom de voiture** : fragile (toute nouvelle voiture ou BoP casse). Nos données ont mieux :
   chaque réglage a son maximum (`TCMax`, `ABSMax`, `MigrationMax`…) et l'état hybride (`MotorState` 0 = absent).
5. **Défauts de la référence à ne pas reproduire** : pression à 0 quand la donnée manque ; température à 0 grisée ;
   couleur du texte du delta inversée (positif en vert) alors que les jauges sont justes ; libellés ABS « Oversteer /
   Understeer » interprétatifs ; limiteur jugé sur 60 km/h fixe ; FCY déduit de 3 secteurs jaunes au lieu de la phase de
   jeu ; jaune seulement dans le secteur courant (pas le suivant) ; débits de ravitaillement et traversées de voie codés en
   dur ; « VE à remettre » qui renvoie un niveau cible et non une quantité ; consigne du menu des stands colorée en vert
   quand elle égale le calcul (frontière avec le conseil).
6. **Comparateur D/E/F** : bonne séparation batterie / VE / carburant, bloc « Objectifs relais » utile, delta lisible.
   Mais c'est une grille de cartes arrondies (rx 9) à titres intérieurs, typographie de site web, rapport à 100–110 px
   (le NeoSuperDash lui donne ~410 px de haut), pas de fenêtres de changement, pas d'états, pas de secteurs colorés,
   pneus sans bandes de température, électronique en petites tuiles. La proposition F (énergie en bandeau) pousse le
   centre vers le bas et rapetisse le rapport. Je ne la retiens pas ; je garde de D/E les objectifs relais et la
   séparation des énergies.
7. **Organisation proposée par ChatGPT** : LEDs en haut, oui ; traces de pédales en haut, non (c'est une page secondaire
   chez Neo, l'œil ne doit pas y aller en ligne droite) ; classement relatif à gauche, oui mais en haut à gauche comme
   Neo ; delta à droite, oui en haut à droite comme Neo (mémoire musculaire des pilotes qui viennent de Neo).

### Erreurs trouvées dans notre propre plugin (à corriger avant le Race Dash)

| Où | Problème | Correction proposée |
|---|---|---|
| `Telemetry.cs` `Voiture.Hybride.Charge_%`, `Course.cs` l. 395, `LiveShare.cs` l. 315/321, `BlackBoxPages.cs` l. 606 | `Battery <= 0` → null : une batterie **vide** (0 %) est affichée comme indisponible | Disponible si `MotorState > 0` et 0 ≤ batterie ≤ 1 ; 0 % reste 0 % ; voiture non hybride = `MotorState == 0` ; donnée ancienne = horodatage > 1 s |
| `Telemetry.cs` `Voiture.Reglages.Regen` | Publie `s.Regen` (mRegen = **puissance instantanée** en kW) sous le nom « réglage » | Renommer en `Voiture.Hybride.Puissance_kW` (signée : recharge / déploiement) ; la consigne reste `GameApi.DeckRegen` (lue au stand, avec l'heure) |
| `BlackBoxPages.cs` l. 227 | Affiche la puissance instantanée si > 0, sinon le niveau : deux grandeurs différentes dans la même case | Deux lignes distinctes, ou la consigne seule avec son heure |
| `Live.cs` | Phase de jeu (FCY, safety car) non lue | Lire `mGamePhase` du ScoringInfo (offset à vérifier sur la structure LMU) |

---

## 3. Matrice des fonctionnalités et des données

Fréquences : celles de nos acquisitions **actuelles** (boucle mémoire LMU 10 Hz dans `Plugin.cs`, SimHub `DataUpdate`,
REST LMU lue en différé, websocket `LiveStandings`). « Cible » = ce que l'écran voudrait ; aucune hausse sans mesure.

| # | Fonction NeoSuperDash | Existant EM | Source | Calcul | Unité | Fréquence (actuelle → cible) | Voitures | Fiab. | Reste à faire |
|---|---|---|---|---|---|---|---|---|---|
| 1 | Rapport engagé | `Sample.Gear` ; SimHub `Gear` | Mémoire t+352 ; SimHub GameData | −1 = R, 0 = N | — | 10 Hz → 30–60 Hz via SimHub | Toutes | A | Prendre le rapport dans `DataUpdate` (aucun accès LMU de plus) |
| 2 | Régime moteur | non lu de LMU | SimHub `Rpms` | — | tr/min | SimHub → 30–60 Hz | Toutes | B | Lire dans `DataUpdate` |
| 3 | Régime de passage par rapport | `Course.Redline` (fiche Lovely `ledRpm`) | Fiche voiture Lovely (téléchargée, en cache) ; repli SimHub `CarSettings_MaxRPM` | Dernier palier > 0 du rapport | tr/min | à la session | Toutes si fiche | B | Repli explicite si fiche absente (« seuil inconnu », barre sans zones) |
| 4 | Couleurs du rapport / shift lights | — | 2 + 3 | % du seuil du rapport engagé | — | 30–60 Hz | Toutes | B | Moteur de rendu |
| 5 | Vitesse | `Sample.Speed` | Mémoire (vecteur vitesse) ; SimHub `SpeedKmh` | ‖v‖ × 3,6 | km/h (mph option) | 10 Hz → 30 Hz SimHub | Toutes | A | — |
| 6 | Pédales accélérateur/frein/embrayage | `Throttle`, `BrakePedal` (bruts) | Mémoire ; SimHub `Throttle/Brake/Clutch` | 0–1 | % | 10 Hz → 30 Hz | Toutes | A | Embrayage via SimHub |
| 7 | Trace pédales/volant | Trace du meilleur tour (Live.cs) | idem | Historique 5 s | % | 30 Hz | Toutes | A | Tampon circulaire côté page |
| 8 | Limiteur stands / limiteur vitesse | `PitLimiter`, `SpeedLimiter`, `LimiterAvailable` | Mémoire t+604/748/656 | — | — | 10 Hz | Toutes | B | Seuil de vitesse de la voie : **inconnu** dans nos sources → afficher l'état, pas un jugement à 60 km/h ; apprendre la vitesse au limiteur engagé |
| 9 | Dans la voie des stands | `InPits`, `PitState` | Mémoire scoring | — | — | 10 Hz | Toutes | A | — |
| 10 | Charge batterie | `Sample.Battery` | Mémoire t+704 (0–1) | ×100 | % | 10 Hz | Hybrides (`MotorState>0`) | A (valeur), **bug** (0 = n/d) | Corriger la disponibilité (§2) |
| 11 | Puissance instantanée recharge/déploiement | `Sample.Regen` (mal nommée) | Mémoire t+768 (mRegen) | signe = sens | kW | 10 Hz → 20 Hz si mesuré | Hybrides | B | Renommer ; vérifier le signe en piste (recharge au freinage) |
| 12 | État moteur électrique | `MotorState` 0–3 | Mémoire t+744 | 0 absent, 1 arrêt, 2 déploie, 3 recharge | — | 10 Hz | Hybrides | A | — |
| 13 | Consigne REGEN | `GameApi.DeckRegen` | REST CarSetupOverview `VM_REGEN_LEVEL` | Lue au stand + 20 s après sortie | niveau | Au stand | Hybrides | A | Toujours avec l'heure de lecture (règle 0.3.0) |
| 14 | Carto moteur électrique | `MotorMap/MotorMapMax` | Mémoire t+758 | 0–10, 20 kW/cran | cran / kW | 10 Hz | Hybrides | A | — |
| 15 | Carto thermique (course/SC) | idem (max ≤ 2) | idem | 0 = Safety car | — | 10 Hz | Non hybrides | B | Libellé seulement si plage reconnue |
| 16 | TC / TC Cut / TC Slip | `TC*`, `*Max` | Mémoire t+750–755 | max 0 = absent | niveau | 10 Hz | Selon voiture | A | — |
| 17 | TC/ABS en action | `TcOn`, `AbsOn` | Mémoire t+746/747 | — | — | 10 Hz → 20 Hz si visible | Selon voiture | B | Mesurer si 10 Hz suffit pour le témoin |
| 18 | ABS | `ABS/ABSMax` | Mémoire t+756 | max 0 = absent | niveau | 10 Hz | GT3 surtout | A | Pas de libellé « survireur/sous-vireur » |
| 19 | Répartition de freinage | `RearBrakeBias` | Mémoire t+664 | (1 − arrière) × 100 | % avant | 10 Hz | Toutes | A | — |
| 20 | Migration | `Migration/Max` | Mémoire t+760 | — | cran | 10 Hz | Selon voiture | A | — |
| 21 | Anti-roulis AV/AR | `AntiSway*` | Mémoire t+762–765 | 0 = OFF, « P » + n | cran | 10 Hz | Selon voiture | A | — |
| 22 | Pression de freinage (VM) | — | REST `VM_BRAKE_PRESSURE` | — | % | au stand | Selon voiture | C | Utile ? À confirmer avec Nathan |
| 23 | Temp. pneus (3 zones + carcasse) | `Tread*`, `Inner*`, `Temp` | Mémoire roues | K → °C, ordre int/ext corrigé par côté | °C | 10 Hz → 5 Hz suffisent | Toutes | A | Choix de la valeur principale (carcasse = celle du jeu, vérifié) |
| 24 | Température idéale de la gomme | `Wheel.Optimal` | Mémoire roue +236 | — | °C | 10 Hz | Toutes | B | Repli : TireManagement REST ; sinon pas de couleur |
| 25 | Pression pneus | `Wheel.Pressure` | Mémoire roue +120 | — | kPa (bar/psi option) | 10 Hz | Toutes | A | **Ne pas** prendre `tireinfo` (valeurs du setup, figées en piste) |
| 26 | Usure pneus | `Wheel.Wear` | Mémoire roue +152 (1 = neuf) | ×100 | % restant | 10 Hz → fin de tour pour la moyenne | Toutes | A | Moyenne/tour du relais (EM) |
| 27 | Gomme par roue | `CompoundIndex/Type`, Front/RearCompound | Mémoire | — | — | session | Toutes | B | Noms de gommes LMU (table) |
| 28 | Crevaison / roue perdue | `Flat`, `Off` | Mémoire roue | — | — | 10 Hz | Toutes | B | Alerte priorité 1 |
| 29 | Temp. freins | `Wheel.Brake` | Mémoire roue +24 | K → °C | °C | 10 Hz → 5 Hz | Toutes | A | Seuils par voiture modifiables (pas 750/850 figés) |
| 30 | Glisse longitudinale par roue | `Wheel.Slip` | Mémoire (rotation × rayon mesuré / vitesse sol) | −1 blocage … +1 patinage | — | 10 Hz → 20 Hz si affichée | Toutes | A | Remplace Viper |
| 31 | Dégâts aéro (8 zones), aileron | `Dents[8]`, `Detached` | Mémoire t+544/542 | 0–2 | — | 10 Hz | Toutes | B | Garage + alerte |
| 32 | Dégâts suspension | — | REST getVehicleCondition | — | — | ~1 s (léger, 0,2 Ko) | Toutes | B | Lire dans le cycle REST existant |
| 33 | Temp. eau / huile / surchauffe | `Water`, `Oil` | Mémoire t+364/372 | — | °C | 10 Hz → 1 Hz | Toutes | A | Surchauffe : drapeau moteur à lire |
| 34 | Énergie virtuelle | `Sample.Energy` ; `Course` VE | Mémoire t+776 ; REST fuelInfo max | ×100 | % | 10 Hz | Hyper, GT3 (si `VeMax>0`) | A | Capacité par la donnée, pas par la classe |
| 35 | Carburant | `Sample.Fuel/FuelCapacity` | Mémoire t+524/608 | — | L | 10 Hz | Toutes | A | — |
| 36 | Conso / tour (dernier, moyenne 5 propres) | `Course` (`VeLastLapRaw`, `VeAvg5Clear`…) | Calcul fin de tour | Moyenne tours sans stand/jaune | %/tour, L/tour | fin de tour | Toutes | B | — |
| 37 | Tours / temps restants sur l'énergie | `Course` | Énergie ÷ conso ; × temps au tour | — | tours, m:s | 1 Hz | Toutes | B | Afficher « — » tant que < 2 tours propres |
| 38 | Besoin jusqu'à l'arrivée, à remettre | `Course` (mêmes noms que NeoRed) | Tours restants × conso − restant | — | %, L | 1 Hz | Toutes | B | Quantité (pas niveau cible) |
| 39 | Ratio carburant (menu, calculé) | `Course`, menu des stands | REST PitMenu + calcul L/%VE | — | L/% | menu 0,5–2 s | Hyper/GT3 | A | Afficher les deux chiffres côte à côte, sans couleur « bon » |
| 40 | Tours restants avec arrêts | `Course` | Temps restant, temps au tour, arrêts | Durée d'arrêt depuis `pitStopTimes` REST + voie mesurée (`Computed`) | tours | 1 Hz | Toutes | B | Pas de table codée en dur |
| 41 | Menu des stands complet | `PitMenu` | REST receivePitMenu | — | — | 0,5 s (écran stands) / 2 s | Toutes | A | Écran Stands |
| 42 | Durée d'arrêt prévue | `Course` | REST pitstop-estimate | — | s | 2 s | Toutes | B | — |
| 43 | Delta au meilleur tour | `Sample.DeltaBest` | Mémoire t+696 (calcul du jeu) | — | s | 10 Hz → 20 Hz | Toutes | B | Référence = meilleur tour du jeu (le dire à l'écran) ; référence équipe possible plus tard |
| 44 | Tour estimé | `Computed.Predicted` | meilleur + delta | — | m:s.ms | 10 Hz | Toutes | B | — |
| 45 | Tour en cours / dernier / meilleur | `IntoLap`, `LastLap`, scoring | Mémoire scoring | — | m:s.ms | 10 Hz | Toutes | A | Meilleur perso séance et « tous temps » (local) |
| 46 | Secteurs et deltas | `LastSector1/2` ; meilleurs secteurs scoring (non lus) | Mémoire scoring | Secteur − meilleur | s | à chaque secteur | Toutes | B | Lire meilleurs secteurs ; violet = record perso |
| 47 | Tour invalide | `Sample.Invalid`, `CountLap` | Mémoire t+745 | — | — | 10 Hz | Toutes | B | — |
| 48 | Position en classe, classement | `Standings` (websocket LMU LiveStandings) | Push LMU | — | — | événement → 1–2 Hz | Toutes | A | — |
| 49 | Écarts devant/derrière | `GapAhead/GapBehind` | Mémoire t+780/784 | devant négatif → |x| | s | 10 Hz → 2 Hz affichage | Toutes | A | Nom et classe via Standings |
| 50 | Écart au leader de classe, meilleur tour de classe | `Standings` | Push LMU | — | s | 1 Hz | Toutes | B | Zone « Référence classe » sur non-hybride |
| 51 | Places gagnées/perdues | Standings | position départ vs actuelle | — | — | 1 Hz | Toutes | C | Position de départ à capter au départ |
| 52 | Drapeau bleu / jaune par secteur | `Flag`, `UnderYellow`, `SectorFlags[3]` | Mémoire scoring | — | — | 10 Hz | Toutes | B | Jaune dans mon secteur **et le suivant** |
| 53 | FCY / safety car | — | `mGamePhase` (à lire) | phase | — | 10 Hz | Toutes | C | Ajouter la lecture |
| 54 | Feux de départ | `StartLight/RedLights` | Mémoire | — | — | 10 Hz | Toutes | B | Écran Grille |
| 55 | Pénalités (nombre, type DT/SG) | `OutstandingPenalties` ; ligne pénalité (Standings) | Mémoire + push | — | — | événement | Toutes | B | Type via standings |
| 56 | Limites de piste | `TrackLimitsSteps`, `LimitsPerPenalty/Point` | Mémoire | pas / 4 = point | — | 10 Hz | Toutes | B | — |
| 57 | Lift & coast (jeu) | `LiftCoast` | Mémoire t+766 (0–255) | /255 | % | 10 Hz | Selon réglage serveur | B | — |
| 58 | Phares / essuie-glaces | `Headlights`, `Wipers` | Mémoire | — | — | 10 Hz | Toutes | B | Phares → mode nuit auto (option) |
| 59 | Heure du jeu / réelle | `TimeOfDay` ; horloge PC | Mémoire | s depuis minuit | hh:mm | 1 Hz | Toutes | A | — |
| 60 | Temps / tours restants séance | `SessionLeft` ; SimHub | Mémoire | — | h:m:s | 1 Hz | Toutes | B | — |
| 61 | Météo actuelle (air, piste, pluie, humidité, vent, nuages) | `AirTemp/TrackTemp/Rain/Wet/Wind/Clouds` | Mémoire scoring | — | °C, %, m/s | 1 Hz | Toutes | B | Vent en km/h |
| 62 | Prévision (5 nœuds) | `GameApi.Weather` | REST sessions/weather, RepairAndRefuel | — | — | à la session / 1 min | Toutes | B | Écran Météo |
| 63 | Adhérence piste | `TrackGrip` | Mémoire scoring +349 | code jeu | — | 10 s | Toutes | C | Table des libellés à vérifier |
| 64 | Nom du virage | Lovely (pistes) | fiche Lovely + `LapDist` | segment | — | 10 Hz | Selon fiche | B | Option, petite ligne |
| 65 | Contact / moteur / en piste | SimHub `EngineIgnitionOn/EngineStarted` ; `GetGameState.MultiStintState` | SimHub, REST | — | — | 1 Hz | Toutes | B | Écrans Contact coupé / Démarrage |
| 66 | Rotary : nom et valeur | `RotaryManager.View(slot)` | Entrées SimHub (≤ 20/s) | — | — | à l'événement | Toutes | B (non testé sur matériel) | Fenêtre de changement + surlignage |
| 67 | Fenêtres de changement de réglage | — | Comparaison de l'état précédent | ≠ → 1,25 s | — | 10 Hz | Toutes | — | Gestionnaire de priorités (§6) |
| **EM** | **Objectifs relais** | Fiche mémo (site) + calculs locaux | Fiche combo en cache local, tours du relais | voir §7 | s, %/tour | fin de tour | Toutes | B | Fonctionne sans site (cibles locales) |

---

## 4. Risques et limites

1. **Cadence des données rapides.** Notre boucle LMU est à 10 Hz ; un rapport/régime fluide demande 30–60 Hz. Solution
   sans lecture LMU en plus : rapport, régime, vitesse, pédales pris dans `DataUpdate` de SimHub (SimHub lit déjà la
   mémoire du jeu). **À vérifier** : cadence réelle de `DataUpdate` (licence SimHub ou non) sur le PC de Nathan.
2. **Puissance hybride et témoins TC/ABS à 10 Hz** : acceptable pour un chiffre, un peu saccadé pour une barre. Option
   mesurée : 20 Hz seulement pendant que le Race Dash est ouvert (la boucle sait déjà faire 30 Hz pour le mur).
3. **Consigne REGEN** : LMU ne la met à jour qu'au stand. Elle est montrée comme « dernière valeur relevée + heure »,
   jamais comme valeur courante.
4. **Seuil de vitesse de la voie des stands** : absent de nos sources. Pas de jugement « trop vite » sans seuil connu.
5. **Fiche voiture Lovely** (régime de passage) : téléchargée depuis GitHub puis en cache ; sans fiche, barre RPM sans
   zones et mention « seuil inconnu ».
6. **USB dédiés (VoCore, USBD480)** : aucune API SimHub vérifiée pour y envoyer notre rendu. Voies possibles, dans
   l'ordre : (a) écran USB reconnu par Windows comme moniteur → notre fenêtre native ; (b) dash Dash Studio minimal avec
   un `WebPageItem` sur notre page locale (signalé instable sur le forum : à tester) ; (c) sinon le Race Dash n'est pas
   proposé sur ce matériel. Jamais de pilote USB parallèle.
7. **WebView2** : déjà utilisé (écran du plugin, mur natif) ; coût mémoire d'un processus Edge par fenêtre à mesurer.
8. **Focus et 120/240 Hz** : fenêtre sans activation déjà en place (`DisplayManager`) ; vérifier l'absence de
   micro-saccades de LMU quand la fenêtre se met à jour.
9. **Rotary** : état initial et déconnexion non garantis par SimHub (déjà documenté) → « inconnu » plutôt qu'une valeur.

---

## 5. Architecture proposée

```
LMU mémoire (boucle 10 Hz existante) ─┐
SimHub DataUpdate (rapport, régime…) ─┼─► RaceDashModel (C#) ──► diffusion locale par groupes ──► page HTML/SVG
REST LMU / LiveStandings (existants) ─┤    valeurs + disponibilité + âge      (WallServer, WebSocket)     (fenêtre native
Course / Computed / Rotary / Fiche ───┘    capacités de la voiture                                         WebView2)
```

- **Aucune nouvelle lecture LMU** : le modèle se remplit dans la boucle actuelle et dans `DataUpdate`.
- **RaceDashModel** : chaque champ = valeur, disponible oui/non, heure. Groupes : *rapide* (rapport, régime, vitesse,
  pédales, delta, puissance hybride ; 30 Hz max), *moyen* (pneus, freins, électronique, écarts ; 5 Hz), *lent*
  (stratégie, relais, classement ; 1 Hz ou fin de tour), *événement* (drapeaux, pénalités, rotary, changements).
- **Capacités** calculées par la donnée, une fois par voiture et à chaque changement : hybride = `MotorState > 0` ;
  VE = max VE > 0 ; ABS/TC Cut/TC Slip/Migration/ARB = leur max > 0 ; seuil RPM connu = fiche présente.
- **Diffusion** : seulement les champs qui ont changé (diff), arrondis à la précision affichée ; rien n'est envoyé si
  aucune fenêtre n'est ouverte. Pas de trafic Cloudflare.
- **Rendu** : page embarquée dans la DLL comme `src/mur`, DOM construit une fois, mises à jour par clé (texte ou
  attribut seulement si la valeur change, exactement comme la maquette), `requestAnimationFrame` plafonné, pause quand la
  fenêtre est cachée.
- **Widgets** déclarent les clés dont ils ont besoin et leurs variantes ; un emplacement a une règle de repli (ex. case 4
  de l'électronique = ABS, sinon migration, sinon vide ; zone hybride = batterie, sinon référence classe).
- **Écrans et commandes** : actions SimHub `RaceDash.Ecran.Course / Garage / Stands / Meteo / Suivant / Precedent`
  (même mécanisme `AddAction` que les actions existantes), à associer dans Control Mapper ou au Stream Deck par le pilote.
  Pas de second système de commandes.
- **Rotary** : lecture de `RotaryManager.View(slot)` (nom, libellé, position, widget, connu, visible). Le Race Dash
  n'interprète pas les entrées.

---

## 6. Organisation graphique (maquette)

Grille fixe 1280 × 750, trois colonnes 440 / 384 / 440, quatre bandes : shift lights (24 px), bandeau d'infos (24 px),
ruban (90 px), corps (380 px), bas (190 px). Réduite proportionnellement aux autres écrans, jamais réarrangée (même
règle que le mur).

**Version 2 (retour de Nathan, 29/11)** : trop chargé, trop de texte. Retirés : cadre Course, régime et pédales,
carto et consigne REGEN, répartition, ARB, migration, eau, huile, dessin de la voiture, libellés explicatifs.

| Zone | Contenu |
|---|---|
| Bande RPM pleine largeur | 46 segments, zones relatives au seuil du rapport engagé, violet au passage |
| Bandeau | Séance, tour, temps restant · drapeaux/pénalités au centre · piste, air, humidité, heure |
| Gauche « Pneus · freins » (haut + corps) | 4 pneus seuls, 3 bandes de température, barre de gomme restante, disque coloré ; temp., usure, pression, frein en chiffres |
| Haut centre « Hybride » | Chevrons de charge et %, puissance instantanée signée (±kW). Sans hybride : cadre retiré, le centre prend toute la hauteur |
| Centre | Vitesse, rapport dont le fond suit le régime, vert au limiteur, rouge clignotant sans limiteur, limites de piste |
| Droite « Chronos » (haut + corps) | Estimé, en cours, dernier, meilleur ; 3 secteurs ; bloc Relais · équipe (écart à l'objectif) ; page Stands au stand |
| Bas gauche « Électronique » | TC, TC Cut, TC Slip, ABS (vide si la voiture ne l'a pas), chiffres de 104 px |
| Bas centre « Delta » | Delta 104 px + barre ±1 s ; résumé du tour au passage de la ligne |
| Bas droit « Énergie » | VE puis carburant, tours restants et conso par tour |

**Version 2 (29/11, après le second audit)** : même direction artistique, mêmes données de démo, comparable à la V1 dans
`maquettes/race-dash/index.html` (touche V). Changements : rapport −25 % (204 px), vitesse 80 px, bloc pneus −21 %
(380 px) avec silhouette vectorielle EM au centre (BB et migration dessus), chronos hiérarchisés (estimé > dernier |
meilleur > en cours), électronique 86 px avec pied ARB AV / ARB AR / carto (grisés si absents), relatif compact en haut à
gauche (position de classe, voiture devant/derrière, écart), traces des pédales sous le rapport, hybride séparé en
« INSTANTANÉ » (barre ±kW) et cadre « REGEN » (consigne relevée au stand + heure), petits textes agrandis (13–16 px).

**Police** : Barlow et Barlow Condensed (Jeremy Tribby), licence SIL Open Font License 1.1 : usage, intégration dans la
DLL et redistribution libres, seule la vente de la police seule est interdite. Le NeoSuperDash utilise Druk Trial
(licence d'essai, non redistribuable) : à ne jamais reprendre.

**Version 3 (29/11, retour de Nathan sur la V2)** : sans traces des pédales, sans puissance instantanée ni consigne
REGEN, sans carto. Hybride = charge seule, en grand. Un **rotary fixe** en haut à gauche, à la place du relatif retiré (fonction, nom de position,
valeur), encadré quand on le tourne, à la place de la fenêtre surgissante. Pneus redessinés sans carrosserie : 4 pneus
arrondis reliés par deux essieux, 3 zones en dégradé, rainures, température de frein colorée.

### 6.2 Écarts restants avec l'écran principal du NeoSuperDash (V2)

| Fonction Neo | V2 | Proposition |
|---|---|---|
| Mini classement 5 lignes, places gagnées/perdues, pénalité par ligne | Relatif 2 lignes | Suffisant en course ; 5 lignes sur un écran Classement |
| Régime en chiffres ; puissance de recharge à la place du régime moteur coupé | Shift lights seulement | Ajouter le régime en petit si Nathan le veut |
| Embrayage, trace volant, trace TC/ABS | Accélérateur et frein | Embrayage inutile en LMU (palettes) ; TC/ABS déjà en témoin |
| Rapport turquoise au stand, rouge en marche arrière, or au dernier rapport | Vert au stand, rouge sans limiteur | Ajouter R en rouge et dernier rapport en or |
| Page glisse 4 roues (auto 3 s) | Absent | Remplacer les traces pédales 3 s quand une roue dépasse le seuil |
| Jauge lift & coast du jeu | Absent | Même emplacement que la glisse, si le serveur l'active |
| Page Pit automatique (demande d'arrêt, ≤ 2 tours d'énergie) | Page Stands au stand seulement | Basculer aussi à la demande d'arrêt |
| Énergie : besoin jusqu'à l'arrivée, temps restant | Tours restants et conso | Remettre « besoin » en petit, ou sur la page Stands |
| Temp. eau/huile | Retirées (retour V1) | Alerte seulement en surchauffe (priorité 1) |
| Jauge de répartition 40–60 | Chiffre | Chiffre suffit |
| Pression de freinage, dégâts aéro/suspension, temps de réparation | Absent | Écran Garage + alerte dégâts |
| Météo prévue | Absent | Écran Météo |
| Nom du virage | Absent | Option, petite ligne |
| Carte de réinsertion, pré-départ, feux, damier, bandeau meilleur tour, DSQ/DNF | Non simulés | Alertes et écrans Grille, prévus §8 |
| Assombrissement auto aux phares | Mode nuit manuel (démo) | Auto aux phares, option |
| Zones tactiles et rôles d'écran | Absent | Actions RaceDash.Ecran.* (§5) |
| Vérification de version sur GitHub | Absent | Inutile : le plugin a sa propre mise à jour |

**Priorités d'affichage** (une seule règle : une alerte ne cache jamais rapport, vitesse, delta ni énergie) :

| Niveau | Exemples | Rendu |
|---|---|---|
| 1 critique | Voie des stands sans limiteur, crevaison/roue perdue, aileron perdu, énergie ≤ 2 tours | Cadre global rouge clignotant ou zone concernée en rouge |
| 2 drapeaux/pénalités | Jaune mon secteur/suivant, FCY, bleu, DT/SG, DSQ | Cadre global coloré + étiquette dans le bandeau ; secteur encadré |
| 3 réglage changé / rotary | TC, BB, menu des stands… | Fenêtre 1,25 s (réglable) sur le cadre Pneus, case associée surlignée |
| 4 passage de ligne | Résumé du tour (temps, conso, usure) | 3 s à la place du delta |
| 5 bascules automatiques | Glisse, lift & coast, page Stands à la demande d'arrêt | Remplacent une zone secondaire seulement |

**Adaptation voiture** (démontrée dans la maquette, états 8 et 9) : hybride absent → la zone devient « Référence
classe » (écart au leader, meilleur tour de classe) ; ABS absent → la case 4 prend la migration ou reste vide « — » ;
VE absente → le carburant prend toute la zone énergie ; les cases communes ne bougent jamais.

---

## 7. Fonctions Endurance Manager

Toutes optionnelles (bouton « Objectifs équipe »), toutes en faits et écarts, sans conseil :

| Donnée | Calcul | Source | Sans site |
|---|---|---|---|
| Rythme moyen du relais / cible | Moyenne des tours propres du relais ; cible = règle validée w × ma moyenne + (1 − w) × moyenne équipe | Tours locaux + fiche mémo | Cible = ma moyenne de la fiche locale, ou absente |
| Écart au rythme cible | moyenne − cible | — | idem |
| VE ou carburant / tour : moyenne relais, cible, écart | Cible = 100 % / tours par relais (règle validée) | Fiche mémo, réglage du relais | Tours par relais saisis localement |
| Usure / tour : moyenne, référence | Usure moyenne par tour du relais vs référence de la fiche | Fiche mémo | Référence locale ou absente |
| Durée du relais, tours faits, temps de conduite | Depuis la sortie des stands / prise du volant | Boucle locale | Oui |
| Tours restants estimés du relais | Énergie restante ÷ conso moyenne | Local | Oui |
| Notifications au passage de la ligne | Résumé 3 s : temps, conso, usure, écart cible | Local | Oui |
| Mur des stands | Seulement des faits utiles au pilote (ex. « prochain pilote prêt » si le mur le fournit) | Site | Non (masqué) |

---

## 8. Écrans et états

Course (maquettée). À dessiner ensuite après validation : **Garage** (état mécanique : 8 zones de dégâts, suspension,
freins, pneus détaillés), **Stands** (menu des stands lu en direct, durée prévue, à remettre, avant/après), **Météo**
(actuelle + 5 nœuds + humidité piste), **Démarrage/Contact coupé** (voiture, circuit, versions), **Grille** (feux,
pré-départ), **Arrivée** (damier, résumé du relais). Le limiteur, les drapeaux, les pénalités, la demande d'arrêt et les
rotaries sont des **états** de l'écran Course, pas des écrans. « Revenir à l'écran principal » = action
`RaceDash.Ecran.Course`.

## 9. Performance et mesures

Objectifs : 30 Hz pour le groupe rapide, rien d'autre au-dessus de 10 Hz ; zéro rendu fenêtre fermée ; DOM figé.
Protocole (reprend `benchmark-0.3.0.md`, PresentMon) : LMU seul, LMU + SimHub, + NeoSuperDash, + Race Dash EM, + cockpit
EM complet ; même voiture, circuit, météo, fréquence écran 120 et 240 Hz ; mesurer CPU, GPU, RAM, FPS, frametime, 1 %
low, latence d'affichage, saccades, focus. Rien n'est revendiqué avant ces mesures sur le PC de Nathan.

## 10. Personnalisation (simple)

Interrupteurs : objectifs équipe, traces pédales, nom du virage, fenêtres de changement (durée), mode nuit (manuel / auto
aux phares, luminosité), unités (km/h-mph, kPa-bar-psi, °C), profil Endurance / Sprint (sprint masque relais et
énergie détaillée) / Minimal (rapport, vitesse, delta, énergie). Mémorisés dans les réglages du plugin.

## 11. Ce qui est fait / à faire

- Fait : audit, matrice, maquette Hypercar 1280 × 750 avec 11 états fictifs (`maquettes/race-dash/index.html`), captures.
- Tests automatisés : aucun (rien de compilé). Essais matériels : aucun.
- Prochaine étape après validation : corriger les 3 erreurs du §2, `RaceDashModel` + diffusion, écran Course réel dans
  la fenêtre native, puis Garage/Stands/Météo.
