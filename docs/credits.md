# Sources, crédits et licences

Ce que le plugin utilise sans l'avoir créé, d'où ça vient et sous quelles conditions. Un crédit ou une licence n'est
jamais une anomalie du contrôle d'identité.

| Source | Ce qui est utilisé | Où dans le code | Licence / conditions | Crédit visible |
| --- | --- | --- | --- | --- |
| Lovely Sim Racing, `lovely-car-data` | Régime de passage par rapport (fiches voiture), téléchargé à l'usage, gardé en cache | `src/LovelyData.cs` seulement (types neutres `src/TrackCarData.cs`) | CC BY-NC-SA 4.0 (indiquée dans le README du dépôt) : citer, pas d'usage commercial, partage dans les mêmes conditions | Écran Assistance › Diagnostic |
| Lovely Sim Racing, `lovely-track-data` | Virages, lignes droites, temps de pénalité et d'arrêt par catégorie | idem | À confirmer sur le dépôt (aucune licence trouvée dans la copie consultée le 06/12/2026) ; mêmes précautions que pour les voitures | idem |
| Le Mans Ultimate (Studio 397) | Mémoire partagée `LMU_Data` et API locale du jeu | `Live.cs`, `LmuApi.cs`, `GameApi.cs`… | Données du jeu lues sur le PC du pilote | — |
| LMU Drive (application tierce) | **Idées seulement** : quelles valeurs afficher (chrono des arrêts, tours depuis la sortie, tour optimal et prévu, micro-secteurs, sortie des stands) et quelles valeurs de la mémoire du jeu lire | `Computed.cs` (notre code, écrit à la 2.5.0), `Telemetry.cs`, `Live.cs` | Aucun code repris d'après les commentaires d'origine (« notre propre code »). Les décalages des structures du jeu ont été « vérifiés contre LMU.Data.Base » (`Live.cs`) : origine de cette référence à confirmer par Nathan (voir ci-dessous) | Mentions gardées dans le code |
| Ancien plugin compagnon de Nathan (0.5) | Moteur de commandes (Black box sur boutons) | `src/commands/` | Code de Nathan, retrouvé en décompilant sa propre DLL (23/11/2026, ILSpy) faute de sources | — |
| SimHub | SDK des plugins | façade `reference/` (jamais livrée) | SDK de SimHub | — |

Changer de source de fiches circuit et voiture : écrire une autre classe `ITrackCarData` ; `Course.cs` ne change pas.
Fiche absente (hors ligne, circuit ou voiture inconnus) : valeurs vides, rien d'autre. Fiche ancienne : la liste est
relue chaque jour, une fiche chaque semaine ; sans connexion la copie gardée sert (état dans le journal).

## Origine des références LMU Drive (étape 6)

- `Computed.cs`, `Telemetry.cs`, `Live.cs` citent LMU Drive comme **inspiration** (les mêmes chiffres), avec notre code.
  Ces mentions restent : elles disent d'où vient l'idée, ce n'est ni une dépendance ni du code repris.
- Point ouvert : « LMU.Data.Base » (`Live.cs`, disposition `LMUWheel`, `LMUCarTelemetry`, pack 4) est la référence qui a servi
  à vérifier les décalages en mémoire. Si c'est une bibliothèque de LMU Drive (lue ou décompilée), seules des positions de
  données en ont été tirées, pas de code ; si c'est la définition officielle de la mémoire partagée de LMU, rien à créditer
  au-delà du jeu. À trancher par Nathan, puis noter ici.
