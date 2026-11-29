# Benchmarks du plugin

Outil permanent, à relancer à chaque version. Trois familles, **jamais comparées entre elles** :

| Famille | Où | Commande | Mesure |
| --- | --- | --- | --- |
| Rejeu | cloud, CI, PC | `dotnet run --project tests/Benchmark -c Release -- --repetitions 3 --etiquette <nom>` (`-f net48` sous Windows) | le code du plugin sur les séances de `tests/Replay/fixtures`, dans l'ordre de `Plugin.ReadGame` : boucle de lecture (P50/P95/P99/max), chaque module, allocations, GC, appels à l'API de LMU par heure, messages du mur équipage |
| Synthétique | idem | même commande | serveur local (mur, écran) : latence, 16 requêtes en parallèle, 48 clients lents, corps trop gros ; file d'envoi au site (dont la file vide) ; journal du diagnostic ; code de liaison |
| PC réel | PC de Nathan | `tests/Benchmark/pc/Mesurer-SimHub.ps1 -Scenario B -Minutes 10` (avec ou sans le plugin) | SimHub entier : CPU (moyenne, P50, P95, P99, max), mémoire privée, working set, poignées, fils, WebView2, taille des données du plugin, croissance par heure |
| Mesure avancée | dans le plugin, PC réel | Diagnostic › Mesure avancée (scénario facultatif), « Arrêter » puis Exporter | voir ci-dessous |
| FPS | PC réel | PresentMon pendant le scénario, puis `tests/Benchmark/pc/Analyser-FPS.ps1 capture.csv -Chauffe 60` | FPS moyens, 1 % low, temps d'image moyen / P95 / P99, saccades |

- Les résultats du rejeu et du synthétique vont dans `--sortie` (JSON complet + résumé Markdown). Ceux qui servent de
  référence sont rangés dans `resultats/` avec le commit et l'environnement dans le nom.
- Le temps est du **temps CPU du fil de rejeu** : les réponses du jeu viennent de la séance, aucune attente réseau.
  « CPU 1 cœur % » = temps de la boucle / durée simulée de la séance, en part d'un cœur.
- Sur le PC : CPU % = temps processeur de SimHub / (durée × cœurs logiques), comme le Gestionnaire des tâches. Le coût
  du plugin = scénario − B00 (SimHub sans le plugin), mêmes conditions, chauffe de 2 min, 3 répétitions.
- `pc/Comparer.ps1 avant.json apres.json` fait le tableau avant/après et refuse deux PC différents.

Matrice B00 à B30 et résultats : [`docs/benchmark-0.3.0.md`](../../docs/benchmark-0.3.0.md).

## Mesure avancée (dans le plugin)

`src/Perf.cs`, coupée par défaut (coupée : une lecture de booléen par point de mesure, aucun minuteur, aucun fichier,
aucune requête ; contrôle `PerfRules`). Allumée :

- Durées en histogrammes géométriques (1 µs → 60 s, classes de 4 %, ≈ 450 classes, 3,6 Ko par partie) : minimum,
  moyenne, P50, P90, P95, P99, maximum, nombre. **Précision : ±2 % sur un centile** (contrôlée de 2 µs à 1 s) ; un
  centile est toujours entre le minimum et le maximum mesurés ; au-delà de 60 s, le maximum exact.
- Échantillonnage : chaque seconde les états (jeu, fenêtre SimHub, écran du plugin, partage) ; toutes les 5 s le
  processus SimHub (CPU, mémoire privée, working set, mémoire .NET, fils, poignées, GC 0/1/2) ; toutes les 10 s les
  processus WebView2 de SimHub, le CPU propre du fil de lecture et les files ; une valeur par minute pour la tendance
  (24 h au plus).
- Compteurs : API LMU (par chemin, échecs, délais, octets, temps de réponse), site (par sorte, erreurs, délais, octets
  envoyés et annoncés reçus, temps de réponse), partage (connexions, coupures, messages complets et rapides, octets
  utiles, plus gros message, messages remplacés avant envoi, images abandonnées), écran (requêtes par page, rendus,
  reconstructions, requêtes page masquée ou fenêtre réduite).
- « Arrêter » fige tout dans un seul instantané (horloge monotone) ; JSON et CSV sortent du même instantané.
- Son propre coût : nombre de mesures × coût d'une mesure (étalonné au lancement) + temps d'échantillonnage.

Quatre niveaux, jamais mélangés : **SimHub entier** (Windows) · **WebView2 de SimHub** · **temps mesuré du plugin**
(temps écoulé, attentes comprises, pas du CPU) · **CPU propre du plugin** (seulement le fil de lecture, lu dans Windows).

Allocations par module : impossibles à attribuer dans SimHub (.NET Framework 4.8 n'a pas de compteur par fil ; le
compteur par AppDomain compte tout SimHub et ne s'éteint plus). Elles sont mesurées dans le rejeu (.NET 8). Pour une
attribution sur le PC : PerfView (Microsoft, gratuit) → Collect › « .NET Alloc » pendant 2 min, puis la vue « GC Heap
Alloc Ignore Free » filtrée sur `EnduranceManager`. Ne jamais forcer le GC pour améliorer un résultat.
