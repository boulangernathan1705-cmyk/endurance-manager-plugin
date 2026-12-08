# Audit Dash EM – DEV #68 (08/12/2026)

Objectif : conserver les six dispositions et le moteur partagé du mur. Aucune valeur simulée dans le mode pilote. Les constats ci-dessous ne valent pas validation dans LMU.

| Cadre | Source / état après correction | Contrôle restant |
|---|---|---|
| Typographie | Chakra Petch et JetBrains Mono embarquées ; valeurs droites, alignements | Contrôle sur écran 7 pouces et textes longs |
| Delta | Compact 352 x 68, 3 décimales, référence meilleur tour, absent sans meilleur tour | Comparer au HUD LMU ; signe et latence |
| Météo | Températures, pluie actuelle et humidité piste ; nœud actuel et futurs, icônes et secondes | Comparer météo LMU, séances longues/courtes et changement de séance |
| Pneus/dégâts | Gomme par roue, température Black Box partagée, couleurs mur, 8 zones et 4 suspensions | 4 gommes mixtes, crevaison, roue perdue, surchauffe, ordre des zones |
| Batterie | SOC LMU/SimHub et puissance couple × régime ; échelle pour cartes 5/10 crans | Vérifier signe récupération/déploiement et pleine puissance LMH/LMDh |
| Course | Type de séance, tour et maximum si fini par tours | P1/P catégorie, fin de course, essais, qualif |
| Secteurs | Derniers secteurs mesurés comparés aux meilleurs secteurs personnels ; pas un delta instantané | Confirmer référence et validité des tours |
| Carburant / VE | Quantité et autonomie existantes ; zéro n'est pas absence | Valider 6 catégories, VE absente, tours propres |
| Conso / rythme | Moyennes existantes ; dépend des tours valides | Essais, qualif, course, invalidation |
| Pit Window | Fin de relais estimée avec marge (même règle que le mur), repère de tour | Arrêt anticipé/undercut non calculé ; pas de fausse fenêtre stratégique |
| Prochain arrêt | Menu demandé (pas une action réelle) et estimation existante | Fraîcheur du menu lors des changements de voiture/session ; libellés de changement |
| Interventions | Temps immobile mesuré, quantité actuelle, menu et durée estimée | Progression réelle et temps restant non fournis ; aucune barre fictive |
| Pit limiter | État du limiteur et vitesse | Distance exacte au box et positionnement non raccordés |
| Trafic | Cadres présents en édition, masqués en direct | Calcul de rattrapage pas encore raccordé ; filtrage multicatégorie, stands et virages |
| Stint | Nombre de tours | Durée du relais non raccordée |
| Cibles | Les options de cible restent sans calcul validé | Conso/rythme cible utilisateur et stratégies à définir |
| Performances | Même WallView, rafraîchissement des SVG uniquement modifiés, lookup DOM par ID | Mesure WebView2 en jeu et coexistence mur+dash, latence vitesse/régime |

Ne pas confondre : tiret avant le premier tour valide = absence normale ; tiret sur champ raccordé = source manquante ; champ non raccordé = travail DEV restant. Les tests navigateur sont des fixtures, pas une preuve de conformité LMU. Ne pas publier en PUBLIC.

## Réactivité : correction DEV

La page complète était lue toutes les 250 ms (~4 Hz). Flux local `/ecran/dash-fast` compact séparé, cible nominale jusqu’à 60 lectures/s uniquement si le dash le demande. Le mur partagé conserve sa fréquence et les calculs lents leur cadence. Vitesse/rapport/RPM modifient seulement le texte SVG ; delta, puissance et LEDs ne sont redessinés qu’en cas de changement. Aucun lissage ni extrapolation ; échantillon de plus de 350 ms refusé. Mesurer fréquence réelle, latence et coût CPU en LMU/WebView2 avant validation. La feuille de route des cadres incomplets est approuvée ; priorité réactivité puis raccordements vérifiables, sans valeurs fictives.

## Trafic et durée du relais — étape DEV

Le calcul utilise les positions scoring déjà lues, écart signé circulaire, observation 1,2 à 3 s, rapprochement dans les deux moitiés de la fenêtre, seuil 2 m/s, maximum 250 m et ETA 12 s. Filtre catégories différentes, garages, stands, faible vitesse, jaune pilote et arrivée. Alerte ponctuelle devant/derrière, deux véhicules au plus, ETA estimée (pas une promesse de dépassement). Pas de lissage de vitesse pilote, pas d’appel réseau supplémentaire. Les seuils restent à valider sur plusieurs circuits. Front peut remplacer le cadre hybride s’ils se chevauchent ; arrière compact sous le delta. Durée de relais calculée uniquement depuis une sortie de stands observée. Distance physique box, progression par opération et stratégie anticipée restent ouvertes.

## Consommation cible et audit stands

Le calcul de budget théorique du mur est déplacé dans WallView/Wall : quantité restante moins réserve (1 L / 2 % VE) + pleins possibles, divisée par les tours restants. Cible par ressource, pour un arrêt de moins ou zéro arrêt si aucun n'est prévu. Le cadre optionnel Consommation affiche la cible lorsque l'option est cochée. Ce n'est pas une garantie de faisabilité : carburant et VE sont deux contraintes indépendantes. Les tests incluent catégorie identique exclue, passage de la ligne, entrée aux stands et échantillons synthétiques du scoring.
La position mPitLapDist est un repère longitudinal du box, pas sa distance physique : le mLapDist sur la branche des stands et la géométrie spatiale expérimentale demandent encore une validation commune. Ne pas afficher un guidage précis avant comparaison LMU. L'API pitstop-estimate fournit une estimation du menu et non une progression mesurée des interventions. Aucun décompte fictif ni statut terminé déduit.

## Ratio et retour après arrêt

Ratio optimal estimé : litres consommés / points de VE consommés, sur les mêmes 2 à 5 tours hors stands avec deux mesures positives ; arrondi au centième supérieur. Pas de valeur si historique insuffisant. Il s'agit d'une estimation fondée sur le rythme mesuré, pas de la consigne optimale interne de LMU ; ratio du menu conservé dans les données mais pas affiché dans ce cadre, aucune modification automatique. Petit ratio doré sur la ligne du libellé CONSO / TOUR, sans troisième ligne ni changement de dimensions ; Hypercar/LMGT3 uniquement. Pit Window : retour en course estimé (position de classe et perte) depuis le calcul Rejoin déjà présent, seulement après un arrêt mesuré. Ce n'est pas une prédiction d'undercut. Contrôle en piste requis. Correction conflit de nom du test Wall et stabilisation du test navigateur de changement de séance en synchronisant sa fixture HTTP.

## Approche box, quantité nette et rythme cible

Le dash affiche un repère longitudinal estimé (mLapDist / mPitLapDist et entrée officielle concordante) uniquement en approche déclarée du box, avec passage de ligne et limites de plausibilité. Ce n'est pas une mesure de distance physique ni une consigne d'alignement. Le ravitaillement affiche une variation nette de quantité depuis le dernier relevé d'approche observé ; si le plugin rejoint directement au box ou perd la séance, pas de mesure inventée. Pneus et réparations restent des demandes/estimations. Rythme : cible manuelle configurable en secondes par cadre, conservée dans la disposition, sans cible imposée. L'undercut nécessite encore des données de rythme/stints adverses fiables. Tests synthétiques ajoutés ; validation native en piste nécessaire.

## Indices d'interventions et optimisation du rendu

Renouvellement constaté par roue : hausse d'usure restante d'au moins deux points ou indice de gomme différent entre approche et arrêt, roue présente aux deux mesures. Ce sont des indices observés, pas un état d'opération ni une confirmation de toutes les roues neuves. Réparation observée si au moins une zone de carrosserie s'améliore ou l'aileron revient. Sans preuve, aucun état terminé. Réinitialisation à sortie/garage/changement de séance. Le flux rapide compte les échantillons acceptés dans la mesure avancée existante. Les chiffres vitesse/rapport/RPM sont modifiés directement, et les éléments SVG rapides conservés lorsque leur topologie ne change pas. Cadence rapide calée sur les créneaux depuis le début de la lecture complète, les créneaux dépassés sont sautés ; cadence historique inchangée sans dash actif ; fréquence effective à mesurer, aucune promesse de 60 Hz en jeu. Undercut et guidage physique restent ouverts : données insuffisantes pour une validation.

## Retour réel du 08/12 — correctifs

Le flux rapide local acceptait uniquement une version officiellement référencée alors que le flux lent acceptait aussi les versions ayant passé la preuve locale. QuickLocal conserve les contrôles de structure, version et valeurs, et la preuve de layout si nécessaire ; Quick réseau inchangé. Secours sur données normales fraîches (horodatage des entrées), pas de valeur simulée ni réutilisation d'une donnée périmée. Chrono courant lu dans le flux rapide (la cadence de la source scoring reste la limite). Format 16:9 natif via largeur de rendu 1066,67 pour hauteur 600, coordonnées exportées inchangées ; pas de déformation des polices. Migration des seuls cadres d'origine et réparation des chevauchements dans la rangée de rotaries standard, options et contrôles choisis conservés. Rayon et taille des valeurs adaptatifs. Carrosserie plus lisible, alerte jaune simplifiée, delta masqué aux stands, pit window sans retour estimé hors course, météo m:ss. Voie des stands / approche distinguées sur la base du repère disponible, pas de guidage fictif. Jauges carburant et VE : quantité et autonomie estimée distincte, — T tant que pas de consommation exploitable.

## Contre-audit Claude (08/12, après 2ff89ba)

**Dash de référence : #68.** Il contient le laboratoire validé de #66 (jusqu'à b73c3ae) et tout #67. Les derniers commits de #66 (DashFeed.cs, /ecran/dash à 10 Hz) forment un second moteur pour les mêmes données : à ne pas intégrer. Ses lectures utiles (régime t+356, régime max t+532) sont déjà dans #68.

**Données rapides absentes en piste : cause confirmée.** Jusqu'à c9edba9, toute image rapide exigeait `Lmu.Trusted`, donc une version de LMU référencée (seule 14200). LMU 1.5 (15000) restait « Unconfirmed » : aucune image rapide, ni dans la boucle principale ni entre deux lectures, et la page n'avait pas de repli. 2ff89ba corrige (QuickLocal + repli). PR #69 ajoute 15000 aux versions vérifiées. QuickLocal garde les contrôles de structure, de valeurs, la même version que la lecture validée et la preuve de disposition si la version est inconnue ; il refuse pendant la preuve. Le flux réseau (Quick) exige toujours une version vérifiée.

**Corrigé dans ce contre-audit :**

| Problème | Cause | Correction |
|---|---|---|
| Vitesse et rapport saccadés | Page qui interroge 60 fois/s, sans lien avec le moment des lectures, une connexion TCP par réponse (`Connection: close`) : images doublées ou sautées | Flux poussé `/ecran/dash-flux` (Server-Sent Events) : chaque nouvelle lecture part dès sa publication, sur une seule connexion. Repli automatique sur `/ecran/dash-fast` |
| 60 Hz inatteignable | Windows dort par pas de 15,6 ms : les créneaux de 16,7 ms sont ratés, environ 30 lectures/s | `timeBeginPeriod(1)` uniquement pendant que le dash lit le flux rapide en piste, rendu aussitôt après |
| Chrono peu réactif | Tour actuel lu dans le classement (mTimeIntoLap, rythme du classement) | mElapsedTime − mLapStartET de la télémétrie ; classement seulement si la télémétrie ne donne pas de départ de tour |
| Images identiques renvoyées | Lecture rapide plus fréquente que l'écriture de LMU | Une lecture de même horloge télémétrie n'est pas republiée |
| Fréquence non mesurée | — | Étiquette DEV : « LMU EN DIRECT · N Hz » = images LMU distinctes reçues par seconde ; compteurs de la mesure avancée « Dash · … » |
| Stands : repère du box affiché en sortie | Même cadre pour toute la voie | Sortie des stands nommée ; repère et avertissement seulement en approche déclarée |

**Vérifié sans changement :** pas d'interpolation ; donnée rapide de plus de 350 ms refusée ; repli sur le flux normal seulement s'il a moins de 750 ms (vitesse, rapport, régime, delta) ou 1,5 s (puissance, chrono) ; même séance, circuit et voiture exigés ; image rapide effacée au garage, hors piste et sur données périmées. Rendu rapide mesuré dans Chromium : 0,5 ms médiane, 1,1 ms au 95e centile par image (environ 3 % d'un cœur à 60 Hz). Cadres lents : recalculés toutes les 250 ms, DOM remplacé seulement s'il change. Mur + dash : boucle principale inchangée à 10 Hz, 5 lectures intermédiaires au lieu de 2 pendant que le dash est ouvert.

**16:9 :** sans débordement ni chevauchement à 1024×600, 800×480, 1280×800, 1920×1080, 1280×480 (5 rotaries HY, 6 GT3). Espaces libres connus : haut de la colonne centrale sans batterie (décision de ne jamais déplacer les cadres) et bande sous le delta réservée au trafic arrière. Rotaries GT3 étroits (≈ 46 px à 1024×600) : lisibilité 7 pouces à confirmer.

**Carburant / VE :** quantité et tours dans chaque jauge, autonomies indépendantes (carburant / conso carburant, VE / conso VE). Écart documenté : le moteur du mur (et du site) moyenne les 5 derniers tours y compris ceux avec passage aux stands ; la Black Box (Course.cs) les exclut. Pendant 5 tours après un arrêt, le dash peut être légèrement plus optimiste que la Black Box. Méthode native de LMU non exposée (aucun champ dans l'API ni la mémoire). Correction recommandée : retirer les tours aux stands dans le salon du site et LocalRoom en même temps (le test de parité l'exige).

**Ratio :** litres par point de VE, unité du FUEL RATIO de LMU (0,05 à 1,10, pas de 0,01). Somme carburant / somme VE sur les 2 à 5 mêmes tours hors stands, arrondi au centième supérieur (marge côté carburant). Tours invalides et neutralisés inclus (consommation réelle). Une valeur hors du domaine du menu s'affiche telle quelle.

**Restent indisponibles ou expérimentaux :** distance physique au box (repère longitudinal seulement ; la géométrie spatiale de la voie des stands, PitEntrySpatial, n'est pas branchée au dash) ; progression des interventions (LMU ne la donne pas) ; undercut (ni rythme ni relais adverses fiables) ; seuils du trafic à valider sur plusieurs circuits ; prévisions météo et cible de rythme à comparer en jeu ; fréquence réelle de LMU (affichée, jamais mesurée sur PC).

## Audit cadre moteur — alertes eau/huile indépendantes

Décision Nathan, 08/12/2026 : LMU colore séparément l'eau et l'huile lorsqu'elles surchauffent. Reproduire les deux alertes indépendantes dans le cadre moteur sans changer sa disposition. Températures déjà lues directement (`mEngineWaterTemp`, `mEngineOilTemp`). À investiguer : `mOverheating`/`OverheatingState` (nature et codage à confirmer sur LMU 1.5), schéma et réponses REST locales autorisées (condition véhicule, données garage/session), propriétés SimHub disponibles. Capturer simultanément HUD, température eau/huile et états bruts lors de surchauffes distinctes, sur plusieurs voitures. Ne pas supposer que le flag général identifie le fluide ; aucune couleur rouge individuelle ni seuil fixe inventé. Priorité aux états natifs, sinon aux seuils propres à la voiture vérifiés en jeu. Garder les chiffres neutres si la source manque. Point ouvert, pas de modification du cadre moteur pour l'instant. Ne pas exploiter RaceOS ni les interfaces d'inscription.

## Audit rotaries — capacités et unités

Les dispositions par défaut gardent les cadres validés ; seule leur rangée de rotaries suit les maxima réellement lus sur la voiture (toutes catégories). Un réglage explicitement non disponible est masqué en pilotage, sans supprimer son cadre dans une disposition personnalisée. MIG reste facultatif. Valeurs invalides ou inconnues : tiret, pas de cran fictif. HY : conversion seulement avec moteur hybride actif/disponible et maximum 5 (10 kW/cran) ou 10 (20 kW/cran), sinon MAP niveau brut si convention inconnue. MIG : conversion en % avant confirmée sur Peugeot 9X8 (5 crans), autres voitures : cran brut jusqu'à validation ; calcul partagé avec Black Box, qui conserve son comportement historique. BB : pourcentage avant natif conservé, anneau neutre en attendant les limites réelles de réglage par voiture. À relever : plage min/max/step BB et correspondance MIG sur les autres Hypercars dans les données garage/setup, sans déduire une plage universelle. Les tests synthétiques ne prouvent pas la réactivité des commandes en piste.

## Décision validée — autonomie native et moteur stratégique commun

Validation du 08/12/2026 : priorité au nombre de tours réellement affiché par LMU, notamment dans les deux jauges carburant et VE, et à toute autre donnée native équivalente. Quantités natives conservées, aucune refonte des cadres. Le Pit Window B2 (fin de relais estimée, bandeau de cinq tours, autonomie avec marge, retour estimé) conserve exactement dimensions, typographie, couleurs, informations et disposition. Pas de modification de la cadence de charge batterie.

### Deux usages, une acquisition commune
- Jauges et données reproduisant le jeu : valeur HUD native exacte si identifiée, sémantique et arrondi validés sur captures simultanées ; sinon estimation du jeu si l'équivalence est démontrée, sinon calcul EM explicitement estimé (~), ou tiret en absence de donnée fiable. Ne pas remplacer un zéro valide par une valeur de secours. Ne pas présenter quantité / expectedUsage comme le chiffre du HUD tant que la concordance n'est pas prouvée.
- Stratégie EM : mesures par tour complet issues du plugin, une seule sélection de tours, résultat et provenance distribués au dash, mur pilote, mur équipage/site, Black Box et overlays. Distinguer affichage natif et autonomie avec marge. Les branches main/dev du site partagent actuellement shared/live.mjs ; LocalRoom.cs et Course.cs divergent sur les cinq derniers tours. Dédupliquer au passage de ligne et après reconnexion, ne pas compter un tour partiel ni plusieurs tours sautés ; conserver les tours réellement consommés, séparer FCY/SC et conditions pluie/sec dans les prévisions, exclure les passages stands des moyennes de roulage, traiter VE absente vs inconnue. Ratio calculé sur mêmes tours appariés. Précision brute jusqu'à affichage. Moyenne pondérée, simple, médiane et marge variable à comparer sur replays, aucune formule nouvelle imposée sans mesures.

### Sources et preuves à réunir avant changement de calcul
- mFuel, mFuelCapacity, mVirtualEnergy : valeurs directes déjà lues.
- TireManagement.expectedUsage.fuelConsumption et virtualEnergyFractionPerLap : estimations LMU déjà lues par LmuApi et utilisées par BlackBoxPages.FuelRows ; source potentielle, pas preuve du nombre de tours du HUD. Vérifier clés, unités, fraîcheur, identité voiture/circuit/session. Examiner aussi fuelInfo et éventuelles recommandations dans RepairAndRefuel, strategy/usage (historique), strategy/pitstop-estimate (durée service) et propriétés SimHub disponibles. Réutiliser les lectures locales existantes ; pas de RaceOS, ni d'augmentation systématique du polling.
- Relever valeurs HUD et sources au même instant : début session sans tour, tour complet, changement de rythme, retour stands/ravitaillement, 0 restant, changement de voiture/session, Hypercar/LMGT3 et LMP2/LMP3/GTE. Comparer les nombres de tours des deux jauges indépendamment, en vérifiant arrondi/troncature et comportement avant historique. Les champs HUD directs et algorithme exact ne sont pas encore confirmés.

### Pit Window : moteur uniquement
Dernière entrée réalisable avec les deux ressources et les réserves, progression dans le tour, consommation jusqu'au box et géométrie des stands validée pour le tracé exact. Si une ressource nécessaire manque, pas de fausse certitude. Fin de course selon leader, rythme et arrivée réelle ; scénarios sur l'ensemble des relais. Perte arrêt = transit mesuré + service prévu LMU, retour estimé avec rythme et trafic ; pas de position inventée, ne pas imposer le dernier arrêt comme prochain. Profil énergétique par portion de piste à tester sans fréquence supplémentaire. Unifier les sorties et les tests plugin/site, sans publier en production avant validation. Aucun changement de code d'exécution dans cette consignation.

## Audit validé — mise en œuvre DEV

Décision utilisateur : appliquer l'audit des 24 cadres sans changement de disposition, et privilégier les valeurs LMU dans les jauges. État de cette passe (pas une validation en piste) :
- Mesures énergie : EnergyMath partagé, métadonnée de tour complet, exclusion des tours interrompus/stands et contrôle des quantités ; moyenne des cinq dernières mesures, ratio apparié, précision conservée jusqu'au calcul. Modèle version 1 (DEV) transmis par LiveShare au mur/dash et prêt pour le site. Le site dispose d'une PR brouillon #1052, non déployée. Le moteur historique des anciens plugins et les moyennes historiques de relais du site restent à migrer après la validation de la reprise multi-pilotes.
- Autonomie : la valeur exacte du HUD n'a pas encore été identifiée ; expectedUsage déjà lu, limité à la voiture/session, sert de secours avant mesures. Toutes les valeurs calculées restent marquées ~ ; aucune fausse valeur HUD. Prévisions avec moyenne des 5 dernières mesures, pas de pondération non testée.
- Stratégie : projection des tours de notre voiture au drapeau du leader, besoins et arrêts minimaux par budgets séparés, null si une ressource requise manque. Dernière entrée stands depuis position/entrée officielle et autonomie avec marge. Ce modèle est longitudinal, pas une preuve de distance physique jusqu'au box. Réserves provisoires historiques 1 L / 2 points VE ; réglages utilisateur, gestion FCY/pluie et modèles de consommation par portion restent à approfondir.
- Chronos : invalidation en rouge, amplitude delta configurable sans changer dimensions, secteurs du tour actuel avec références valides antérieures et dernière boucle visible brièvement. Violet classe à confirmer.
- Météo : humidité moyenne native mAveragePathWetness, cache static réinitialisé ; confirmer équivalence HUD et icônes.
- Drapeaux : jaune local distinct de jaune ailleurs ; alerte trafic maintenue si jaune distant. Localisation précise de la zone à vérifier. Trafic : horizon 12 s, portée adaptée au rapprochement, anti-clignotement de 0,5 s ; à éprouver en course.
- Stands : cadre sortie conservé limiteur désactivé ; temps d'immobilisation au service observé et non à toute immobilisation dans la voie. Pas de compte à rebours fictif. La géométrie commune des stands (autre chantier) doit encore être intégrée pour la distance physique, consommation jusqu'au box et position de retour. La prédiction de retour réutilise encore un arrêt mesuré : durée native prévue + transit à raccorder ensuite.
- Batterie : cadence charge inchangée, validation de l'état moteur 1..3 avant puissance calculée, signe/échelles à confronter à la télémétrie réelle.
- Restent ouverts : alertes eau/huile indépendantes, plage BB et MIG autres modèles, autonomie exacte HUD, neutralisations, profil énergétique, optimisation de tous les relais, distance physique box et progression réelle du service. Aucun déploiement production, aucun changement de dispositions personnalisées. Tests Replay et Chromium ajoutés ; ne pas annoncer un ZIP validé avant la CI du dernier commit.
