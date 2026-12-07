# Sources, crédits et licences

Ce que le plugin utilise sans l'avoir créé, d'où ça vient et sous quelles conditions. Un crédit ou une licence n'est
jamais une anomalie du contrôle d'identité.

| Source | Ce qui est utilisé | Où dans le code | Licence / conditions |
| --- | --- | --- | --- |
| Le Mans Ultimate (Studio 397) | Mémoire partagée `LMU_Data`, API locale et classement en direct du jeu | `Live.cs`, `LmuApi.cs`, `GameApi.cs`, `Standings.cs`… | Données du jeu lues sur le PC du pilote. Positions en mémoire : voir `telemetrie-lmu.md` |
| `SharedMemoryInterface.hpp` de LMU (Studio 397) | Référence officielle des positions en mémoire ; en-têtes non redistribués, pas dans le dépôt | `Live.cs`, `tools/lmu/verifier-offsets.py` | Vérifié le 06/12/2026 : `telemetrie-lmu.md`. Sources historiques (pyLMUSharedMemory, « LMU.Data.Base ») : origine non confirmée, plus utilisées |
| LMU Drive (application tierce) | **Idées seulement** : quelles valeurs afficher (chrono des arrêts, tours depuis la sortie, tour optimal et prévu, micro-secteurs, sortie des stands) | `Computed.cs`, `Telemetry.cs`, `Live.cs` (notre code) | Aucun code repris ; mentions d'inspiration gardées dans le code |
| NeoRed | Origine des chiffres de course (`Course.*`) : mêmes calculs, noms EM depuis la 0.5 (`neored.md`) | `Course.cs` | Aucun code ni nom repris |
| Ancien plugin compagnon de Nathan (0.5) | Moteur de commandes (Black box sur boutons) | `src/commands/` | Code de Nathan, retrouvé en décompilant sa propre DLL (23/11/2026) |
| SimHub | SDK des plugins, WebView2 de SimHub | façade `reference/` (jamais livrée) | SDK de SimHub |
| Newtonsoft.Json | Lecture et écriture JSON | partout | MIT, fourni par SimHub |

## Lovely Sim Racing (retiré le 06/12/2026)

De la 0.4.x au 06/12/2026, le plugin téléchargeait les fiches `lovely-track-data` et `lovely-car-data`
(Lovely Sim Racing, licence CC BY-NC-SA 4.0 indiquée dans leurs README) pour 8 chiffres de course : nom de fichier
du circuit, nombre de virages, virage en cours (nom et numéro), temps de référence drive-through, stop-and-go et
arrêt, régime de passage par rapport. Décision de Nathan : plus de dépendance à Lovely. Aucun consommateur trouvé
(écrans, mur, black box, Stream Deck, site) ; aucune donnée native LMU ou SimHub équivalente ; les 8 noms sont
retirés, sans valeur de remplacement. Aucune donnée Lovely n'a été copiée dans le plugin. L'ancien cache
(`%LOCALAPPDATA%\EnduranceManager\Combos\lovely`) est effacé au démarrage (`LovelyCacheCleanup.cs`, seulement les
fichiers que le plugin y écrivait). Ce qui manque pour la stratégie des stands : `donnees-stands.md`.
