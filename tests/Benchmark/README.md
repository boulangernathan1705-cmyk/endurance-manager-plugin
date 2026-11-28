# Benchmarks du plugin

Outil permanent, à relancer à chaque version. Trois familles, **jamais comparées entre elles** :

| Famille | Où | Commande | Mesure |
| --- | --- | --- | --- |
| Rejeu | cloud, CI, PC | `dotnet run --project tests/Benchmark -c Release -- --repetitions 3 --etiquette <nom>` (`-f net48` sous Windows) | le code du plugin sur les séances de `tests/Replay/fixtures`, dans l'ordre de `Plugin.ReadGame` : boucle de lecture (P50/P95/P99/max), chaque module, allocations, GC, appels à l'API de LMU par heure, messages du mur équipage |
| Synthétique | idem | même commande | serveur local (mur, écran) : latence, 16 requêtes en parallèle, 48 clients lents, corps trop gros ; file d'envoi au site (dont la file vide) ; journal du diagnostic ; code de liaison |
| PC réel | PC de Nathan | `tests/Benchmark/pc/Mesurer-SimHub.ps1 -Scenario B04 -Minutes 10` | SimHub entier : CPU (moyenne, P50, P95, P99, max), mémoire privée, working set, poignées, fils, WebView2, taille des données du plugin, croissance par heure |

- Les résultats du rejeu et du synthétique vont dans `--sortie` (JSON complet + résumé Markdown). Ceux qui servent de
  référence sont rangés dans `resultats/` avec le commit et l'environnement dans le nom.
- Le temps est du **temps CPU du fil de rejeu** : les réponses du jeu viennent de la séance, aucune attente réseau.
  « CPU 1 cœur % » = temps de la boucle / durée simulée de la séance, en part d'un cœur.
- Sur le PC : CPU % = temps processeur de SimHub / (durée × cœurs logiques), comme le Gestionnaire des tâches. Le coût
  du plugin = scénario − B00 (SimHub sans le plugin), mêmes conditions, chauffe de 2 min, 3 répétitions.
- `pc/Comparer.ps1 avant.json apres.json` fait le tableau avant/après et refuse deux PC différents.

Matrice B00 à B30 et résultats : [`docs/benchmark-0.3.0.md`](../../docs/benchmark-0.3.0.md).
