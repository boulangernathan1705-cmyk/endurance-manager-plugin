# Stands du mur pilote par la carte LMU (DEV, 08/12/2026)

Remplace la collecte des stands (compteurs 20 entrées / 20 sorties, captures `.jsonl.gz`, onglet Collecte, essais
Imola 0.4.12-0.4.13, apprentissage par 2 passages complets). Ces méthodes sont retirées du code. Code : `src/PitMap.cs`
(DEV seulement), appelé par `LiveShare.LocalTraffic`. Tests : `tests/Replay/PitMapChecks.cs`.

## Méthode

1. **Carte.** `http://localhost:6397/rest/watch/trackmap` : type 0 = piste, type 1 = voie des stands. Refusée si la
   boucle de la carte s'écarte de plus de 5 % de la longueur du tour du jeu (autre tracé du même circuit).
2. **Bretelles.** Un écart durable de 8 m prouve que la voie se sépare ; la bretelle est placée là où la ligne des
   stands quitte la ligne de la piste (2,5 m). Une sortie qui longe la piste à quelques mètres fait donc partie de la
   voie (correctif du 08/12 après l'essai de Nathan : voiture sur la ligne de sortie dessinée déjà en piste).
3. **Calage sur le tour.** Les voitures en piste à moins de 300 m des bretelles donnent la relation entre la carte
   (x/z) et la distance LMU (`mLapDist`). Médiane de 8 relevés au moins, écart ≤ 6 m. Le sens de la carte (avec ou
   contre le tour) est choisi par le plus petit écart. Contrôle : longueur de voie entre 30 m et la moitié du tour.
   Aucun passage aux stands n'est nécessaire : quelques secondes de roulage suffisent.
4. **Voitures dans la voie.** Placées par leur position réelle sur la ligne des stands (x/y/z), en proportion entre
   les deux bretelles. La distance LMU n'est plus utilisée dans la voie (elle saute et reste sur la piste).
   Une voiture compte comme dans la voie si `mInPits` est vrai, ou si elle est à 7 m de la piste et 3 m plus près de
   la voie, ou si elle est plus près de la voie que de la piste en entrant ou sortant (`mPitState` 2 ou 4) ou en y
   étant déjà au relevé précédent.
5. **Lignes du limiteur.** Seule donnée apprise : le changement de `mInPits` d'une voiture dans la voie, entre deux
   relevés de moins de 0,5 s, avec un déplacement continu. Une IA renvoyée au garage par LMU (essais) saute : jamais
   comptée. Une ligne est retenue quand 2 passages tombent à 8 m l'un de l'autre. En attendant, la zone limitée est
   estimée (marge de 15 % de la voie, 80 m au plus) et dessinée **en pointillés**.
6. **Mémoire.** Les deux lignes sont gardées dans `Documents\Endurance Manager\Stands-limiteur.json` (clé
   circuit|longueur, avec les bretelles de la carte : un circuit modifié est réappris).

## Affichage (mur pilote `src/mur/index.html`)

| Libellé | Sens |
| --- | --- |
| STANDS · LECTURE DE LA CARTE LMU | Carte demandée au jeu |
| STANDS · CALAGE SUR LA CARTE LMU | Carte lue, attente des voitures en piste près des bretelles |
| STANDS · CARTE LMU · LIMITEUR EN APPRENTISSAGE | Voie dessinée, traits du limiteur en pointillés |
| (aucun) | Voie et limiteur mesurés |
| STANDS · CARTE LMU INDISPONIBLE | Carte absente ou inutilisable : secours (catalogue, Stands.json, mesure LMU) |

## Essai en piste

Road Atlanta (entrée), Spa (sortie), Imola (non-régression), essais avec IA. Vérifier : voie dessinée en quelques
secondes, voitures qui suivent la bretelle sans saut, traits pleins après 2 passages par le limiteur, fichier
`Stands-limiteur.json` créé, et voie juste dès le départ à la séance suivante.
