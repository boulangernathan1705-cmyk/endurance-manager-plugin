# Sources, crédits et licences

Ce que le plugin utilise sans l'avoir créé, d'où ça vient et sous quelles conditions. Un crédit ou une licence n'est
jamais une anomalie du contrôle d'identité.

| Source | Ce qui est utilisé | Où dans le code | Licence / conditions | Crédit visible |
| --- | --- | --- | --- | --- |
| Lovely Sim Racing, `lovely-car-data` | Régime de passage par rapport (fiches voiture), téléchargé à l'usage, gardé en cache | `src/LovelyData.cs` seulement (types neutres `src/TrackCarData.cs`) | CC BY-NC-SA 4.0 (indiquée dans le README du dépôt) : citer, pas d'usage commercial, partage dans les mêmes conditions | Écran Assistance › Diagnostic |
| Lovely Sim Racing, `lovely-track-data` | Virages, lignes droites, temps de pénalité et d'arrêt par catégorie | idem | À confirmer sur le dépôt (aucune licence trouvée dans la copie consultée le 06/12/2026) ; mêmes précautions que pour les voitures | idem |
| Le Mans Ultimate (Studio 397) | Mémoire partagée `LMU_Data` et API locale du jeu | `Live.cs`, `LmuApi.cs`, `GameApi.cs`… | Données du jeu lues sur le PC du pilote | — |
| SimHub | SDK des plugins | façade `reference/` (jamais livrée) | SDK de SimHub | — |

Changer de source de fiches circuit et voiture : écrire une autre classe `ITrackCarData` ; `Course.cs` ne change pas.
Fiche absente (hors ligne, circuit ou voiture inconnus) : valeurs vides, rien d'autre. Fiche ancienne : la liste est
relue chaque jour, une fiche chaque semaine ; sans connexion la copie gardée sert (état dans le journal).
