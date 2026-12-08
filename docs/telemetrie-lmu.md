# Télémétrie LMU : d'où viennent les positions en mémoire

État au 06/12/2026. **Toutes les positions lues ont été vérifiées contre la référence officielle du jeu : aucun écart.**
Aucun offset ni calcul n'a été modifié.

## Ce que le plugin lit

- Mémoire partagée **`LMU_Data`** (`LmuMemory` dans `src/Live.cs`) : taille lue 324 820 octets, infos de séance à 1632,
  voitures à 2192 (584 octets chacune, 104 au plus), télémétrie à 128 468 (1888 octets par voiture, roues de 260 octets).
- API locale du jeu (`localhost:6397`, `LmuApi.cs`, `GameApi.cs`) et classement en direct (`localhost:6398`, `Standings.cs`).

## Vérification du 06/12/2026

Référence : le dossier `<LMU>\Support\SharedMemoryInterface\` du PC de Nathan, 3 fichiers © Studio 397 / Motorsport Games.

| Fichier | Date | SHA-256 |
| --- | --- | --- |
| `SharedMemoryInterface.hpp` | 22/09/2026 | `a82833d5e9e277a7c3af8802518e35ea62f4ec7c7c7c9083650282e4edf1f8bf` |
| `InternalsPlugin.hpp` | 02/04/2026 | `9b6ee8cf610fa5049b18df580a9a9bc9ebb91346fc466584d576a6442abcf68f` |
| `PluginObjects.hpp` | 02/04/2026 | `f65f1d2226af1acb277f8337fb10d8955db384118fc36eef95ea446be058e247` |

**Ces fichiers ne sont pas dans le dépôt** : leur licence permet de s'en servir pour écrire un plugin, mais interdit de
les redistribuer ou de les modifier. Seules des positions et des noms de champs (des faits) sont notés ici.

Méthode : `python3 tools/lmu/verifier-offsets.py <dossier>` compile les en-têtes tels quels avec clang pour Windows x64
(comme le jeu : `long` sur 4 octets, `#pragma pack(4)` des structures rF2, alignement normal des structures de
`SharedMemoryInterface.hpp`), lit la disposition réelle, puis compare :

1. les 8 constantes de `LmuMemory` : toutes identiques (`scoringInfo` 1632, `vehScoringInfo` 2192, `VehicleScoringInfoV01`
   584, `telemetry` 128 464, `telemInfo` 128 468, `TelemInfoV01` 1888, 104 voitures, `TelemWheelV01` 260) ;
2. les **280 lectures** de `src/` (`Live.cs`, `Course.cs`, `Computed.cs`, `LiveShare.cs`, `BlackBoxPages.cs`,
   `PitCapture.cs`) : chacune tombe au début d'un champ officiel, et ce champ est celui que le code croit lire
   (relu à la main : `mVirtualEnergy` à 776, `mFuel` à 524, `mTireCarcassTemperature` à 204 de la roue, `mPitState` à 457,
   `mTimeGapCarAhead` à 780, `mVehicleModel` à 796…).

Le script garde la liste des 150 champs lus avec leur nom officiel : si une mise à jour de LMU déplace un champ, il le
dit par son nom. Essai fait en élargissant un champ dans une copie de l'en-tête : écart trouvé. Le relancer à chaque mise à jour
de LMU qui change `SharedMemoryInterface.hpp` (pas dans la CI, puisque l'en-tête ne peut pas être dans le dépôt).

La taille officielle de la structure est 324 824 octets (4 octets de remplissage final) : le plugin en lit 324 820,
tout ce qui contient des données.

## Les trois références citées jusqu'ici

| Référence | Ce que c'est | Statut |
| --- | --- | --- |
| `SharedMemoryInterface.hpp` (LMU) | Définition officielle de la mémoire, livrée avec le jeu | **Référence du plugin depuis le 06/12/2026.** Offsets vérifiés, aucun écart |
| pyLMUSharedMemory (`lmu_data.py`) | Bibliothèque Python tierce, citée comme source des offsets dès le 05/10/2026 (synchroniseur du site `connectors/lmu-sync/live.go`, retiré en v1.51) | Source historique. Auteur, dépôt et licence **non retrouvés**. N'est plus une référence : ses positions sont celles du fichier officiel |
| « LMU.Data.Base » (`LMUWheel`, `LMUCarTelemetry`) | Nom apparu le 23/11/2026 (plugin 2.5, étude de LMU Drive) | **Origine toujours non confirmée.** Ces noms **ne sont pas** dans les en-têtes officiels (les champs y sont dans `TelemWheelV01` et `TelemInfoV01`). Plus cité dans le code |

Aucun code de ces sources n'est dans le plugin. Les champs ont aussi été contrôlés en jeu sur le PC de Nathan
(19/11/2026 : `mSoC` et les « place gaps » écartés, leurs valeurs ne sont pas des pourcentages ni des secondes) et le rejeu
vérifie les valeurs lues dans de vrais enregistrements LMU (`enregistrements/*.emrec`).

## Ce qui est à nous

Tout le code de lecture, les conversions (unités, pourcentages) et les calculs (`Live.cs`, `Course.cs`, `Computed.cs`,
`Telemetry.cs`) : écrits pour le plugin.

## Constats pour plus tard (rien de changé)

- **Verrou officiel non utilisé.** L'en-tête décrit un verrou (`LMU_SharedMemoryLockData`, `LMU_SharedMemoryLockEvent`)
  et deux évènements de nouvelle image (`LMU_Data_HoldEvent`, `LMU_Data_DataEvent`). Le plugin copie la mémoire sans
  eux : une copie peut rarement mélanger deux images. Étudié le 06/12/2026 et écarté, remplacé par un contrôle des horloges : [compatibilite-lmu.md](compatibilite-lmu.md).
- **Version du jeu disponible.** `generic.gameVersion` (position 64) permettrait le « Contrôle de compatibilité LMU »
  prévu dans la phase 1 de #59 : fait, voir [compatibilite-lmu.md](compatibilite-lmu.md).

## Risques

- Une mise à jour de LMU qui change la taille ou l'ordre des structures décale les lectures : relancer le script.
- Les champs propres à LMU (fin de `TelemInfoV01` et de `TelemWheelV01`) sont les plus exposés.
