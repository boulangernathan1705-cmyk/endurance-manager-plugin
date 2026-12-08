# Géométrie spatiale commune — essai DEV 0.5

> **Retiré le 08/12/2026** : méthode remplacée par [stands-carte-lmu.md](stands-carte-lmu.md). Document gardé pour l’historique.

## Périmètre

Mur pilote uniquement. Le code est indépendant des noms de circuit et s'applique à toutes les variantes disponibles si la carte native type 0/type 1 permet d'identifier une séparation et une jonction. Le catalogue publié est inchangé et reste le secours. Dans cette seule compilation DEV, un candidat peut temporairement remplacer l'affichage même sur un tracé déjà calibré afin de tester toutes les variantes. La méthode Imola existante est conservée pendant la phase d'observation. Aucun changement de la mémoire, des calculs de course, de la collecte existante ou du site.

## Méthode et limites

- Carte native chargée hors du fil de lecture, limitée à trois tentatives par contexte circuit/longueur/session ; une réponse tardive ne peut pas remplacer le contexte actif.
- Les repères géométriques de séparation et de jonction sont les franchissements du corridor 8 m déjà utilisé par PitCalibration.MapGates, pas des limites officielles LMU. La carte et l'ordre des segments doivent être cohérents.
- Deux passages complets concordants (quatre repères à ±8 m, sans rupture) sont nécessaires pour activer un candidat en mémoire, non validé. Les lignes du limiteur sont observées indépendamment. Aucune persistance du candidat ni écriture de catalogue. Les calibrations publiées restent intactes et sont utilisées si aucun candidat n'est disponible.
- Projection de la position sur la branche et interpolation par morceaux entre les quatre repères ; fondu symétrique aux extrémités, contrôle de proximité en 3D et rejet d'une correction supérieure à 100 m. La distance corrigée sert uniquement au dessin. Distance LMU conservée pour l'observation du limiteur, les secteurs et les mesures.
- Une carte absente, ambiguë, discontinue, des passages non observés ou des sauts de distance qui empêchent l'apprentissage déclenchent le maintien du comportement précédent. Une voie très proche de la piste peut ne pas satisfaire le corridor 8 m. Aucune géométrie universelle réelle n'est prouvée avant essais.
- Les limites numériques sont des seuils de l'algorithme de projection, pas un jugement des valeurs physiques LMU. Ce premier prototype ne promet pas d'éliminer tous les sauts. La transition d'activation du candidat, les passages simultanés et les faux positifs doivent notamment être observés.
- Seul le ZIP DEV active le moteur. Aucun déploiement.

## Protocole commun

1. Vérifier la compilation (CI), installer le ZIP DEV cumulatif avec rotaries #64.
2. Choisir la variante exacte, ouvrir le mur, rouler avec des IA ; observer au moins deux passages complets. La mention « GÉOMÉTRIE SPATIALE DEV · NON VALIDÉE » indique un candidat activé.
3. Vérifier un passage complet après activation, en vue du pilote et des adversaires : séparation, entrée limiteur, sortie limiteur, jonction ; aucune téléportation ni capture d'une voiture qui reste sur la piste. Tester le bouclage de la ligne d'arrivée si pertinent.
4. Retour garage, changement de session, changement de tracé et retour au tracé précédent ; vérifier que les repères ne traversent pas les contextes.
5. Conserver les captures existantes et les observations par variante, y compris les causes de fallback. Mesurer la fluidité et le coût de la boucle avec un plateau chargé. Pas de validation ni d'écriture du catalogue avant contrôle manuel.
6. Pendant la même séance, tester quatre rotaries, les modes d'affichage, les impulsions et la reconnexion.

Priorité initiale : Spa (sortie), Road Atlanta (entrée), Imola (non-régression), Long Beach, Le Mans. Puis toutes les autres variantes du catalogue. Les 38 lignes suivantes sont l'inventaire interne au dépôt, non une liste officielle exhaustive du jeu.

| ID | Circuit | Variante | Essai réel du nouveau moteur |
|---|---|---|---|
| bahrain.gp | Bahreïn | Grand Prix | À tester |
| bahrain.endurance | Bahreïn | Endurance | À tester |
| bahrain.outer | Bahreïn | Outer | À tester |
| bahrain.paddock | Bahreïn | Paddock | À tester |
| fuji.gp | Fuji | Grand Prix | À tester |
| fuji.classic | Fuji | Classic sans chicane | À tester |
| lemans.24h | Le Mans — Circuit de la Sarthe | 24 Heures | À tester |
| lemans.mulsanne | Le Mans — Circuit de la Sarthe | Mulsanne sans chicanes | À tester |
| monza.gp | Monza | Grand Prix | À tester |
| monza.curva-grande | Monza | Curva Grande | À tester |
| portimao.wec | Portimão — Algarve | Grand Prix / WEC | À tester |
| portimao.elms | Portimão — Algarve | ELMS | À tester |
| sebring.full | Sebring | Circuit complet | À tester |
| sebring.school | Sebring | School | À tester |
| spa.wec | Spa-Francorchamps | Grand Prix / WEC | À tester |
| spa.endurance | Spa-Francorchamps | Endurance — stands spécifiques | À tester |
| spa.elms | Spa-Francorchamps | ELMS | À tester |
| imola.wec | Imola | Grand Prix / WEC | À tester |
| imola.elms | Imola | ELMS | À tester |
| cota.gp | Austin — COTA | Grand Prix | À tester |
| cota.national | Austin — COTA | National | À tester |
| interlagos.gp | Interlagos | Grand Prix | À tester |
| lusail.gp | Lusail — Qatar | Grand Prix | À tester |
| lusail.short | Lusail — Qatar | Short | À tester |
| silverstone.elms | Silverstone | Grand Prix ELMS | À tester |
| silverstone.wec | Silverstone | Grand Prix WEC — Wing | À tester |
| silverstone.national | Silverstone | National | À tester |
| silverstone.international | Silverstone | International | À tester |
| paul-ricard.elms | Paul Ricard | ELMS principal | À tester |
| paul-ricard.1a | Paul Ricard | 1A | À tester |
| paul-ricard.1a-v2 | Paul Ricard | 1A-V2 | À tester |
| paul-ricard.1a-v2-short | Paul Ricard | 1A-V2 Short | À tester |
| paul-ricard.3a | Paul Ricard | 3A | À tester |
| barcelona.gp | Barcelone-Catalogne | Grand Prix sans chicane finale | À tester |
| daytona.road | Daytona | Circuit routier d’endurance | À tester |
| laguna-seca.full | Laguna Seca | Circuit complet | À tester |
| road-atlanta.full | Road Atlanta | Circuit complet | À tester |
| long-beach.street | Long Beach | Circuit urbain | À tester |

Les résultats synthétiques sont distincts des essais réels. Aucun circuit n'est déclaré validé dans ce document.
