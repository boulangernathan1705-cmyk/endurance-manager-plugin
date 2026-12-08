# Lecture de LMU : compatibilité et fiabilité

Chantier 0.5 du 06/12/2026, sur la base de la PR #60 (`382f925`). Aucun offset, calcul ni fréquence modifié.
« Mesuré » : sur le PC de Nathan, LMU 1.4.2.0, Imola, 38 voitures. Le reste est dit.

## Cartographie

Un seul fil lit la mémoire (`Plugin.ReadGame`, 10 fois par seconde, 30 quand une page du site regarde la voiture). Une
copie (`buffer`), lue par `LmuMemory.Read`, sert à tout ; aucun module n'ouvre `LMU_Data` pour en lire le contenu.

| Donnée | Lecteur | Consommateurs |
| --- | --- | --- |
| Voiture du joueur (`Sample`) | `LmuMemory.Read` | Télémétrie, relais, profils, Stream Deck, mémo (`Recorder`), bilan |
| Copie entière | `Computed`, `Course`, `BlackBoxPages`, `LiveShare`, `PitCapture` (DEV), `DeckPitScoring` | Stands, chiffres de course, relatif, murs, partage, collecte |
| API 6397, lecture | `GameApi`, `LmuApi`, `LiveShare`, `PitMenu`, `ApiSamples` | Arrêt, météo, réglage, numéros, menu des stands |
| API 6397, écriture | `LmuTransport`, `Profiles`, `BlackBox`, `LmuOptionsClient` | Commandes : indépendantes de la mémoire |
| WebSocket 6398 | `Standings` | Pénalités, niveaux du plateau |

Les modules ne travaillent que si la boucle dit « en piste » : la protection tient donc en un seul point.

### Problèmes trouvés et corrigés

1. Rien ne contrôlait la version du jeu ni les valeurs (NaN, infini, nombre de voitures négatif).
2. Classement et télémétrie pouvaient désigner deux voitures différentes sans que ce soit vu.
3. Une mémoire refusée par Windows passait pour « jeu fermé » ; une mémoire trop courte relançait une erreur toutes les 5 s.
4. Après une erreur de lecture ou un arrêt des modules, la dernière donnée restait publiée.
5. Les images rapides (30/s) contournaient les contrôles de la boucle.
6. État du jeu et estimation d'arrêt gardés sans limite quand leur route ne répond plus ; chiffres de course figés si leur
   calcul échoue.

Règle (Nathan, 06/12/2026) : **faire confiance aux données de LMU, sécuriser seulement la manière de les lire.** Les
2000 °C de pneus mesurés ce soir-là étaient réels (surchauffe volontaire) : aucune limite physique dans la garde.

## La garde (`src/LmuGuard.cs`)

| État | Quand | Ce que fait le plugin |
| --- | --- | --- |
| Compatible | Version vérifiée, valeurs correctes | Tout |
| Version non vérifiée | Version inconnue, disposition prouvée 2 s de suite | Tout sur ce PC. **Rien au site** (mémo, partage), pas de collecte |
| Indisponible | Hors piste, chargement, valeur illisible, copie instable | Moins d'une seconde : lecture sautée, dernière image gardée. Plus : modules de télémétrie en attente |
| Incompatible | Version inconnue et disposition fausse 5 s, ou mémoire trop courte | Télémétrie suspendue. Commandes utilisables |
| Inaccessible | Windows refuse la mémoire | Idem |
| Fermé | `LMU_Data` n'existe pas | Comme avant |

- `gameVersion` (position 64) vaut 14200 pour la 1.4.2.0 (mesuré, égal à la version de l'exe). C'est toujours la
  version **de la lecture en cours** : 0 (LMU qui démarre) est « inconnue », jamais la version vue avant. Une version
  vérifiée n'a pas de preuve à refaire, donc l'oublier ne coûte rien. 0 en piste : lecture refusée.
- **Ce qui part au site** (partage, mémo, collecte DEV) est décidé sur la lecture qui vient d'être contrôlée
  (`LmuGuard.Trusted` : donnée de conduite d'une version vérifiée), jamais sur la précédente.
- **Preuve d'une version inconnue** : nom de chaque voiture et circuit écrits à deux endroits, position du joueur, fin de
  bloc. Sur toutes les voitures, donc la taille des blocs est prouvée aussi. Ce n'est pas une validation : deux champs
  échangés au milieu d'un bloc passeraient, d'où l'absence d'envoi au site.
- **Confiance de la séance** : une seule lecture d'une version non vérifiée marque la séance (`LiveSession.Unverified`)
  jusqu'à sa fin. Elle n'est ni envoyée ni gardée dans la mémo, quelle que soit la version quand elle se termine. Les
  séances d'avant gardent leur état. La marque n'est jamais écrite dans le fichier.
- Le retour à la normale est automatique.
- Politique de la version non vérifiée validée par Nathan le 06/12/2026.

## LMU 1.5.0.0 (08/12/2026)

- `gameVersion` lu sur le PC de Nathan : **15000** (journaux du plugin 0.4.15 : « version 1.5.0.0 (non vérifiée) »).
- En-tête livré avec le jeu (`Support\SharedMemoryInterface`) comparé à celui de la 1.4.2 : `SharedMemoryInterface.hpp`
  et `PluginObjects.hpp` identiques ; `InternalsPlugin.hpp` gagne seulement `Innovative` (7) dans `IP_VehicleClass`
  (`PaceCar` reste 8). `tools/lmu/verifier-offsets.py` : 318 lectures OK. 15000 ajouté aux versions vérifiées.
- Nouvelle lecture : `mVehicleClass` (télémétrie, position 826) pour reconnaître Innovative sur notre voiture. Les autres
  familles restent reconnues par leur nom (inchangé).

## Verrou officiel : étudié, pas utilisé

Mesuré : les deux évènements de nouvelle image sont manuels (les attendre ne vole rien aux autres), le verrou est pris
0,125 % du temps, une copie dure 31 µs (p50), 86 µs (p99) et **0,33 % des copies croisent une écriture du jeu**.

- Prendre le verrou demande d'écrire dans la mémoire du jeu. Le fil de lecture est en priorité basse : arrêté par Windows
  pendant qu'il le tient, il ferait attendre LMU ; SimHub tué à ce moment le laisserait pris.
- Attendre les évènements ferait lire à 100 Hz ou plus au lieu de 10, sans besoin.
- **Choix** : copie sans verrou, les deux horloges du jeu relues après. Si l'une a bougé, la copie est refaite (3 fois au
  plus, sans attente). Encore instable après 3 copies : **la lecture est ignorée** (ni enregistrée, ni lue, ni envoyée),
  comptée comme une lecture refusée ; rien n'est effacé, la suivante arrive à l'heure habituelle. Plus d'une seconde
  d'instabilité : indisponible. Même règle pour les lectures rapides (30/s) : copie instable ou d'une autre version que
  la lecture contrôlée, elle est sautée. Cela ne voit pas une écriture commencée avant la copie et dont l'horloge était
  déjà passée.

## Ce que la garde refuse (et rien d'autre)

Technique seulement : NaN ou infini, nombres de voitures et indices hors limites, mémoire trop courte, voiture différente
entre classement et télémétrie, version pas encore écrite (0 en piste), copie instable. Données non initialisées
**constatées** : 0 kelvin sur un pneu ou un frein (une lecture en quittant la piste, 06/12/2026 : 1 sur 229), longueur de
circuit à 0 (chaque distance est divisée par elle).

Simplifié le 06/12/2026 (plus de limite physique) : vitesse (700 m/s), énergie (-101 à 201 %), usure (-10 à 110 %),
horloge (-60 s à 1 000 000 s), longueur de circuit (100 km). Pour une version inconnue seulement, la preuve de disposition
garde le sens des champs (un réservoir contient quelque chose, le carburant y tient, l'énergie est un pourcentage) ;
pneus et freins n'y sont plus jugés (limites à 10 000 °C et 5 000 kPa retirées). Aucune valeur n'est jamais modifiée.

## Fraîcheur des données

- Moins d'une seconde de lectures refusées ou instables : dernière image gardée (pas de clignotement).
- Plus de 3 s sans conduite (hors piste, jeu en pause 5 s, horloge du jeu figée, données refusées), LMU fermé ou
  illisible : `Plugin.Stale` retire une fois ce qui montrait la voiture comme actuel : `Telemetry.*`, Stream Deck,
  `Course.*` (inconnus, jamais 0), pages de la black box, mur pilote (« hors ligne »), trafic, overlays, réponses de
  l'API locale. Le mur équipage n'est plus « en direct » 20 s après le dernier envoi (règle du site, inchangée).
- Les historiques (tours, consommation, relais, arrêts, chronos) ne sont pas touchés. Tout revient seul à la lecture
  valide suivante.

## API locale

Les 14 routes lues ont répondu 200 avec leurs champs (mesuré). Une route absente ou un JSON coupé donne « inconnu » pour
sa seule fonction ; l'état du jeu, l'estimation d'arrêt, l'état de la voiture et les infos de séance s'effacent après
10 s sans réponse. À chaque nouvelle séance et quand LMU se tait, ces réponses sont oubliées : l'estimation d'arrêt
d'une séance n'est jamais montrée dans la suivante. Aucune requête en plus. Les routes en erreur sont nommées dans le
diagnostic DEV, d'après les requêtes déjà faites.

## Essais réels du 06/12/2026

Observés en lecture seule, plugin installé inchangé (`1e8cb14`) ; la garde lancée à part, pas encore dans SimHub.

| Situation | Constat |
| --- | --- |
| Garage et piste, essais relancés, essais puis qualifications | Version 14200 stable, même voiture dans les deux blocs |
| Imola, Toyota GR010 puis Spa, Ferrari 296 LMGT3 | Voiture et circuit suivis |
| LMU quitté puis relancé, Road Atlanta, Oreca 07 | Version lue 0 au démarrage, puis 14200. `LMU_Data` n'a pas été vue disparaître : un autre programme peut la garder ouverte, la disparition seule ne dit donc pas « jeu fermé » |
| En quittant la piste | Une lecture à 0 kelvin et 0 de pression, encore « en piste » : refusée par la garde (1 sur 229 à Road Atlanta, aucune lecture valide refusée) |

Coût de la garde : 7 µs par lecture (p50), 21 µs (p99), dix fois par seconde. Avant, à Imola (38 voitures, 60 s) : SimHub
119 % d'un cœur, 499 Mo. **Reste à faire** : essai du zip dans SimHub, mêmes mesures après.

## Essai « Serveur local » en échec sur le PC (06/12/2026)

Cause probable, pas encore vérifiée sur le PC : SimHub ouvert, son plugin tient le port 8686 sur toutes les adresses ;
Windows laissait alors le serveur du test prendre 8686 sur 127.0.0.1 seulement, et les essais « tablette » (adresse du
réseau) arrivaient au serveur de SimHub, qui n'a pas la clé du test. Corrigé : le port est pris en exclusif (sinon le
suivant), et le test vérifie que son serveur est bien sur le réseau. À confirmer en relançant les contrôles SimHub ouvert.

## Après une mise à jour de LMU

Sur un PC, le jeu lancé et en piste :

1. `dotnet run --project tests/Replay -c Release -f net48 -- lmu 60 "<dossier LMU>"` : version, état de la garde, preuve de la
   disposition, empreintes des en-têtes, routes de l'API. Lecture seule.
2. Empreintes différentes de [telemetrie-lmu.md](telemetrie-lmu.md) : `python3 tools/lmu/verifier-offsets.py <dossier>`.
3. Capturer une séance avec l'enregistreur DEV et la rejouer : `-- rejouer <f.emrec>`, puis les tests complets.
4. Tout correspond : ajouter la version à `Verified` (`LmuGuard.cs`), les empreintes à `telemetrie-lmu.md`, compiler en DEV.
5. Essai en piste (garage, piste, stands), puis diffusion. Écart : corriger les positions avant d'ajouter la version.

## À reprendre ailleurs (pas touché)

- « localhost » coûte environ 2 s par nouvelle connexion (LMU n'écoute qu'en IPv4) ; les enregistrements sont indexés par adresse.
- Le plugin n'envoie pas de « fin de direct » au site en quittant la piste : le mur équipage attend ses 20 s.
- `BlackBox.Pneus.*.Reste` vaut 0 quand aucune voiture n'est lue (comportement d'avant, interface non touchée).
- `mPitState` 5 et `mSectorFlag` 11 ne sont pas prévus par le code. Rotaries et entrée des stands : déjà recensés.
