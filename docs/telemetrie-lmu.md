# Télémétrie LMU : d'où viennent les positions en mémoire

État au 06/12/2026. Rien n'a changé dans les offsets ni les calculs.

## Ce que le plugin lit

- Mémoire partagée **`LMU_Data`** (`LmuMemory` dans `src/Live.cs`) : taille 324 820 octets, infos de séance à 1632,
  voitures à 2192 (584 octets chacune, 104 au plus), télémétrie à 128 468 (1888 octets par voiture).
- API locale du jeu (`localhost:6397`, `LmuApi.cs`, `GameApi.cs`) et classement en direct (`localhost:6398`, `Standings.cs`).

## Les trois références citées dans le code

| Référence | Ce que c'est | Statut |
| --- | --- | --- |
| `SharedMemoryInterface.hpp` (dossier `Support\SharedMemoryInterface` de LMU) | Définition officielle de la mémoire, livrée avec le jeu | **Référence à privilégier.** Pas disponible ici : vérification formelle des offsets en attente |
| pyLMUSharedMemory (`lmu_data.py`) | Bibliothèque Python tierce de lecture de cette mémoire, citée comme source des offsets dès le 05/10/2026 (synchroniseur du site `connectors/lmu-sync/live.go`, retiré en v1.51), puis dans le plugin | Citation confirmée par l'historique Git ; auteur, dépôt et licence **non retrouvés** (recherche web du 06/12/2026 sans résultat) |
| « LMU.Data.Base » (`LMUWheel`, `LMUCarTelemetry`, pack 4) | Nom apparu le 23/11/2026 (plugin 2.5, étude de LMU Drive) | **Origine non confirmée.** Hypothèses : bibliothèque de LMU Drive, ou noms de structures du fichier officiel. Aucune ne l'emporte sans le fichier |

Aucun code de ces sources n'est dans le plugin : seules des positions de données (nombres) ont été reprises. Les champs
ont été contrôlés en jeu sur le PC de Nathan (19/11/2026 : SoC et « place gaps » écartés) et le rejeu vérifie les valeurs
lues dans de vrais enregistrements LMU (`enregistrements/*.emrec`).

## Ce qui est à nous

Tout le code de lecture, les conversions (unités, pourcentages) et les calculs (`Live.cs`, `Course.cs`, `Computed.cs`,
`Telemetry.cs`) : écrits pour le plugin.

## Ce qu'il faut pour trancher (à récupérer sur le PC de Nathan)

1. `<dossier de LMU>\Support\SharedMemoryInterface\` en entier (au moins `SharedMemoryInterface.hpp` et les en-têtes
   qu'il inclut). Dossier de LMU par défaut : `C:\Program Files (x86)\Steam\steamapps\common\Le Mans Ultimate`.
2. Chercher `LMU.Data.Base.dll` dans le dossier de SimHub et dans celui de LMU Drive : sa présence et son éditeur
   (Propriétés › Détails) disent d'où vient le nom.

Avec le fichier officiel : comparer chaque offset de `Live.cs` (taille des structures, `#pragma pack`, position de
`LMUWheel` et de la partie LMU de la télémétrie), écrire le tableau de correspondance ici, et garder notre code s'il est juste.

## Risques

- Une mise à jour de LMU qui change la taille ou l'ordre des structures décale toutes les lectures. Le plugin ne contrôle
  pas encore la version de la mémoire : prévu dans la phase 1 de #59 (« Contrôle de compatibilité LMU »).
- Les champs propres à LMU (après la partie rF2 de la télémétrie) sont les plus exposés.
