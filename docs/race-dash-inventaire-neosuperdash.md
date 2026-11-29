# Race Dash EM — inventaire de référence NeoSuperDash 1.6.1.3

29/11/2026, audit du ZIP « LMU NeoSuperDash 1.6.1.3 (1).zip » transmis par le pilote. Lecture de l'archive et des .djson/.metadata, noms de fonctions JS et aperçu PNG. Pas d'exécution des DLL ni de copie des ressources.

## Faits vérifiés

- Auteur indiqué : Haagel. Dashboard 1.6.1.3, SimHub 9.11.17 dans les métadonnées, 1280 × 750. Sept écrans/calques principaux (Ignition Off, Welcome, Foreground, Main, Garage, Weather, Background), dont Main/Garage/Weather marqués in-game.
- 14 fichiers .djson au total (32 définitions d'écran/calque au total) ; 13 widgets/définitions annexes : LeftWidgets, Mini_Leaderboard et ses variantes, Mini_WeatherNode, Parts, TopLeft_class/race, TopRibbon, TyreandBrakeLeft/Right, TyresMini, WeatherNode. Deux scripts JS (2055 et 337 lignes ; inventaire des familles, pas portage du code).
- Dépendances indiquées par How-To.txt : NeoRed.lmuDataPlugin 1.6.1.2 et Viper.PluginCalcLngWheelSlip 1.5.2.0. Nombreuses ressources et polices, dont des versions Trial : ne rien redistribuer sans autorisation.

## Organisation graphique et comportements à préserver

| Zone / famille | Référence observée | Cible EM |
|---|---|---|
| Ruban supérieur | Jauge ERS segmentée/chevrons, puissance regen et cartographie, trace pédales ; pages alternatives pédales/météo | Jauge vectorielle originale proche du jeu, lecture rapide ; alternatives conditionnelles selon voiture |
| Centre | Vitesse, régime/redline, rapport massif, limite de vitesse/pit limiter, indicateurs | Hiérarchie identique, contraste fort, alertes visibles sans texte superflu |
| Haut gauche | Référence chrono et mini leaderboard classe/course | Bloc encadré, positions et écarts confirmés |
| Bas gauche | ABS, TC, TC Cut, TC Slip en cadres colorés ; voiture de dessus avec 4 pneus (usure/température/pression), freins, suspension, équilibre/ARB/migration | Conserver organisation mécanique, jauges et repères ; valeur réelle et widget explicitement associé au rotary surligné si pertinent |
| Haut droit | Delta positif/négatif via deux jauges, nom virage ; chronos current/best/last et secteurs | Jauge graphique, signes, secteurs et état non disponible |
| Bas droit | Tours, temps de séance/horloge, VE et carburant, estimation de tours/temps et quantité nécessaire | Deux jauges clairement distinctes, stratégie EM et chiffres réels (aucun conseil) |
| Foreground | Drapeaux, départ, pénalités, radar/surround map, réglages voiture et stands (18 groupes), assombrissement | Priorité visuelle déterministe. Pas de masquage permanent des données. Examiner correspondance avec Black Box EM. |
| Garage | Pneus, freins, éléments voiture, dégâts, VE, fuel ratio, durée/carburant | Écran dédié, pas de données de piste inventées |
| Météo | Prévisions et noeuds temporels, état actuel, ruban de progression | Identifier données source et fraîcheur avant toute implémentation |

## Contrat de conception

Reproduire la richesse ergonomique, pas les fichiers tiers : design original vectoriel, cadres fins mais lisibles, couleurs fonctionnelles, fond sombre, véritables jauges graduées et segments. Ne pas remplacer par une grille uniforme de petites cartes. À 7 pouces : lisibilité à distance, rapport/vitesse et delta dominants. Préserver les fonctions qui ne figurent pas dans un premier aperçu ; états non disponibles distincts de zéro. Pas de recommandation automatique ou de donnée simulée présentée comme réelle.

Le rotary reste un outil indépendant ; il affiche le nom choisi même sans équivalent dans le dash. Le surlignage est facultatif et seulement sur un widget associé. Intégration au moteur d'affichage natif, puis voie USB SimHub distincte si possible.

## Avant développement du Race Dash

- Matrice de chaque donnée et formule : source existante EM/SimHub/LMU, unité, disponibilité par classe, fréquence, fraîcheur. Inventaire ci-dessus n'est pas une validation de tous les calculs. Examiner notamment énergie batterie vs VE, puissance réelle vs consigne garage, pression/températures, glisse longitudinale, historique pédales, secteurs, estimation relais, météo, dégâts et alertes.
- Éviter les deux DLL supplémentaires si nos sources suffisent ; pas de promesse avant vérification. Aucune nouvelle interrogation LMU en double. Pas de recopie de JS ni de police ou image propriétaire.
- Maquette à valider pour Main (surtout jauges et cadres), puis Garage/Weather. Ne pas prendre l'ancienne maquette simplifiée comme référence.
- Comparer performances avec NeoSuperDash sur le PC du pilote, mêmes conditions et même fréquence écran. Ne pas déclarer le dash fini avant tests du vrai rendu et des données.

Le présent document est un inventaire fonctionnel, pas un nouveau dashboard exécutable.
