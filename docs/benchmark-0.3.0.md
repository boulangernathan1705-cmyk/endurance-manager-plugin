# Benchmark 0.3.0 : avant / après

Outil permanent : `tests/Benchmark` (rejeu et synthétique), `tests/Benchmark/pc/Mesurer-SimHub.ps1` (PC réel),
« Mesure avancée » dans Diagnostic (`src/Perf.cs`, plugin dans SimHub réel). Mode d'emploi : `tests/Benchmark/README.md`.

**Ce qui est mesuré ici** : rejeu et synthétique, sans SimHub ni LMU, sur une machine cloud (Ubuntu 24.04, .NET 8,
Xeon 2,1 GHz, 4 cœurs, 3 répétitions). **Rien ici ne vaut pour le PC de Nathan (5800X3D)** : les familles « SimHub réel »,
« LMU réel » et « matériel » restent à mesurer (sessions A à D, `docs/tests-manuels-0.3.0.md`). Aucun chiffre n'est
inventé : les fichiers bruts sont dans `tests/Benchmark/resultats/`.

- Avant : commit `4baae1a` (`avant-4baae1a-cloud-linux.json`)
- Après : commit `98fd053` (`apres-98fd053-cloud-linux.json`), même commande, même machine

## Rejeu Le Mans · Peugeot 9x8 (39 tours, 85 342 lectures à 10 Hz)

| Mesure | Avant | Après | Lecture |
| --- | --- | --- | --- |
| Boucle P50 | 9,3 µs | 9,0 µs | identique (bruit) |
| Boucle P95 | 486–496 µs | 467–485 µs | identique (bruit) |
| Boucle P99 | 608–713 µs | 548–615 µs | identique (bruit) |
| CPU, 1 cœur | 0,064–0,066 % | 0,059–0,063 % | identique (bruit) |
| Allocations par lecture | 46 719 o | 46 614 o | identique |
| GC gen0 par séance | 31–33 | 31–32 | identique |
| **Appels API LMU par heure** | **5 407** | **1 849** | **−66 %** |
| dont lecture de la recharge | 3 600 | 42 | lue au stand et 20 s après la sortie, plus en piste |
| Mur équipage, messages / h | 3 600 | 3 600 | inchangé (fréquence gardée) |
| Mur équipage, octets / h | 2,08 Mo | 2,08 Mo | inchangé |

Paul Ricard · Oreca 07 (pas d'hybride) : identique avant/après (1 806 appels API/h, 0 lecture de recharge).

Modules (moyenne µs, 1re répétition, Le Mans) : mur local 333 → 316, message équipage 127 → 127, Computed 5,8 → 5,7,
Course.Update 14,3 → 13,3. Le menu des stands passe de 14,7 à 42,7 µs en moyenne sur Le Mans mais valait déjà 42,8 µs
sur Paul Ricard avant : réponse simulée, sensible au bruit, pas un changement du code.

**Conclusion** : la boucle de lecture ne coûte ni plus ni moins (aucun code ajouté dans le chemin chaud hors
`Perf.Begin()`, une lecture de booléen quand la mesure est coupée). Le gain réel est côté LMU : 3 558 requêtes HTTP
locales de moins par heure de course en hybride.

## Synthétique

| Scénario | Avant | Après |
| --- | --- | --- |
| Serveur local, `/vue` une par une, P50 | 651 µs | 931 µs (un fil court par requête, coût de création) |
| `/vue`, 16 en parallèle, P99 | 2,67 s | 0,20 s |
| 48 clients lents, connexions encore ouvertes après 8 s | 10 | 0 |
| 48 clients lents, une requête normale de la même adresse | 9,2 s | refusée (limite 6 par adresse) ou 1,7 ms |
| Corps de 200 Ko | 200 (lu tronqué et traité) | 413 |
| File d'envoi vide | « vérifié » sans requête | rien de confirmé (`null`), 0 requête |
| Écriture d'une séance en file, P50 | 120 µs | 78 µs |
| Journal coupé / allumé, par ligne | 0,08 / 1,15 µs | 0,06 / 1,10 µs |
| Lecture d'un code de liaison | 0,53 µs | 1,29 µs (domaines vérifiés ; mis en cache dans la boucle) |

## Tableau des indicateurs demandés

« Rejeu » = machine cloud, sans SimHub. « PC » = à mesurer en sessions B et D (`Mesurer-SimHub.ps1` + Mesure avancée).

| Indicateur | Avant | Après | Évolution | Objectif | Verdict |
| --- | --- | --- | --- | --- | --- |
| CPU moyen (fil de lecture, rejeu, 1 cœur) | 0,065 % | 0,061 % | bruit | ne pas monter | VALIDÉ (rejeu) · À TESTER SUR SIMHUB |
| CPU P95 / P99 / max de SimHub | — | — | — | stable 2 h | À TESTER SUR SIMHUB |
| RAM moyenne / max de SimHub | — | — | — | < +20 Mo/h | À TESTER SUR SIMHUB |
| Allocations par lecture (rejeu) | 46 719 o | 46 614 o | = | ne pas monter | VALIDÉ (rejeu) |
| GC gen0 par séance Le Mans (rejeu) | 31–33 | 31–32 | = | ne pas monter | VALIDÉ (rejeu) |
| Fils / poignées de SimHub | — | — | — | stables | À TESTER SUR SIMHUB |
| Boucle principale P50 / P99 (rejeu) | 9,3 / 608–713 µs | 9,0 / 548–615 µs | bruit | ne pas monter | VALIDÉ (rejeu) |
| Fréquence réelle de lecture | 10 Hz | 10 Hz | inchangée | inchangée | VALIDÉ (code) · PC via Mesure avancée |
| Temps de démarrage du plugin | — | — | — | — | À TESTER SUR SIMHUB |
| Ouverture des pages de l'écran (`/etat`) | — | Mesure avancée « écran du plugin » | — | < 50 ms | À TESTER SUR SIMHUB |
| Ouverture des commandes | — | — | — | — | À TESTER SUR SIMHUB |
| Application d'un profil | — | affichée (« en x s ») | — | — | À TESTER SUR LMU |
| Appels API LMU / h (hybride) | 5 407 | 1 849 | −66 % | baisser | VALIDÉ (rejeu) |
| Messages WebSocket / h (équipage) | 3 600 | 3 600 | = | inchangé | VALIDÉ (rejeu) |
| Volume réseau / h (équipage) | 2,08 Mo | 2,08 Mo | = | inchangé | VALIDÉ (rejeu) |
| Taille max des files | séances : illimitée par liaison ; rapports : illimitée | rapports : 200 en attente, 30 jours | bornée | bornée | CORRIGÉ (rapports) |
| Latence du mur | — | — | — | — | À TESTER SUR MATÉRIEL |
| Croissance mémoire en session longue | — | — | — | aucune continue | À TESTER SUR SIMHUB (session D) |
| Coût de WebView2 | — | compté par `Mesurer-SimHub.ps1` (processus enfants) | — | — | À TESTER SUR SIMHUB |
| Coût du diagnostic (journal coupé / allumé) | 0,08 / 1,15 µs par ligne | 0,06 / 1,10 µs | = | négligeable | VALIDÉ (synthétique) |
| Coût de la Mesure avancée coupée | — | 0 octet alloué sur 100 000 appels | — | nul | VALIDÉ (contrôle `PerfRules`) |

## Référence réelle : PC de Nathan (29/11/2026, 0.3.0 `53c7e97`)

Fichiers bruts : `tests/Benchmark/resultats/pc-nathan-reference-53c7e97.{json,csv}`. 16 cœurs, LMU en piste et au garage.

| Partie | Nombre | Moyenne | P50 | P99 | Max |
| --- | --- | --- | --- | --- | --- |
| Lecture complète (en piste) | 3 142 | 0,116 ms | < 0,25 ms | 0,5 ms | 11,06 ms |
| Lecture complète (hors piste) | 956 | 0,068 ms | < 0,25 ms | < 0,25 ms | 7,0 ms |
| Mémoire LMU | 4 098 | 0,054 ms | < 0,25 ms | < 0,25 ms | 6,9 ms |
| Partage équipe (complet) | 314 | 0,11 ms | < 0,25 ms | 1 ms | 4,7 ms |
| Overlay relais | 314 | 0,056 ms | < 0,25 ms | < 0,25 ms | 6,2 ms |
| **Écran du plugin (`/etat`)** | 266 | **56,1 ms** | **48 ms** | **> 100 ms** | **193,6 ms** |

SimHub : 5,78 % du CPU, 585,6 Mo, 17 937 GC gen0 (relevé de Nathan, 846 s). Le fichier exporté dit 419 s, 7,78 %,
614,3 Mo et 12 462 GC : défaut de la mesure 0.3.0, l'arrêt figeait les parties mais pas la durée, le CPU, la mémoire
ni le GC (corrigé, voir plus bas). Les deux relevés viennent de la même séance.

Lecture : 4 098 lectures en 419 s = 9,8 Hz, P99 0,5 ms (objectif < 2 ms). **VALIDÉ (PC)**, le moteur n'est pas touché.
Écran : au-dessus de l'objectif de 50 ms. **À REMESURER** avec la mesure détaillée ci-dessous.

## Mesure avancée détaillée (après la référence)

Ce qui a changé dans `src/Perf.cs` (contrôle `PerfRules`, `tests/Replay/Consolidation.cs`) :

- **Arrêt** : tout est figé (parties, compteurs, durée, CPU, mémoire, GC). La page et l'export montrent les mêmes chiffres.
- **Histogramme** : classes géométriques de 1 µs à 60 s, 4 % de large (≈ 450 classes, 3,6 Ko par partie, mémoire fixe).
  Précision ±2 % sur toute la plage : vérifiée à 0,015 ms et à 150–195 ms. Minimum et maximum exacts gardés.
- **SimHub entier** : CPU (tous les cœurs et un cœur), GC gen0 / gen1 / gen2, mémoire privée au départ, moyenne,
  maximum, à l'arrêt et en Mo/h, mémoire .NET, une valeur par minute dans l'export (24 h au plus).
- **Plugin mesuré** : temps des parties extérieures (lecture du jeu + `/etat`) en ms par seconde et en part du temps CPU
  de SimHub, et **CPU propre du fil de lecture** (lu dans Windows toutes les 10 s). L'écart avec le CPU de SimHub entier
  est ce que font SimHub, ses dashs, ses autres plugins et FMT companion.
- **Fréquence réelle** : intervalle entre deux lectures en piste (histogramme) et lectures par seconde en piste.
- **Compteurs** : requêtes à l'API de LMU (en tout et par chemin), requêtes au site (par sorte), messages et octets du
  partage, connexions au relais, octets de `/etat` et du mur. Les appels faits par FMT companion (DLL) ne sont pas comptés.
- **Files** (toutes les 30 s) : séances et rapports en attente, connexions ouvertes de l'écran et du mur.
- **Écran découpé** : `8 total` par sorte de page (léger, Commandes, Diagnostic, Stream Deck, Dashs), `8a` construire
  l'état, `8b` JSON, `8c` envoi, puis `8d` à `8o` chaque morceau (liaison, disque des files, états, notes de version,
  suivi, détection Stream Deck, mesure, dashs, valeurs Stream Deck, commandes FMT, sauvegardes, profils). Commandes
  FMT : `9a` attente du fil de SimHub, `9b` lecture avec la liste, `9c` sans la liste.

Optimisations : seulement celles qui ont une cause trouvée. La liste des commandes FMT n'est relue que sur la page
Commandes (`b810e84`) ; le dossier des rapports en attente était compté deux fois par lecture de l'écran (une seule
maintenant). Le reste attend la prochaine mesure PC.

## Allocations par module (point 12)

Dans SimHub (.NET Framework 4.8), aucun compteur d'allocations par fil : seul le total du processus existe
(`AppDomain.MonitoringTotalAllocatedMemorySize`), et une fois allumé il ne s'éteint plus. Il n'est donc pas utilisé
dans le plugin. Les allocations par module sont mesurées dans le rejeu (.NET 8, `GC.GetAllocatedBytesForCurrentThread`,
colonne « Octets alloués / appel », `tests/Benchmark/resultats/allocations-par-module-cloud-linux.md`).

Le Mans · 9x8 : les deux gros postes sont le **mur local** (≈ 261 Ko par appel, une fois par seconde, seulement quand
un mur est affiché) et le **message du mur équipage** (≈ 112 Ko par seconde, partage allumé). Le reste fait moins de 7 Ko
par appel. Ce n'est pas une lenteur (0,34 ms et 0,13 ms en moyenne) : c'est du travail pour le GC gen0. On n'y touche
pas sans mesure PC qui le montre (les moteurs restent tels quels).

## Mesures à faire sur le PC (non faites ici)

Avec `Mesurer-SimHub.ps1` (CPU et mémoire de SimHub, poignées, fils, WebView2) et la Mesure avancée du plugin
(temps de chaque partie de la lecture, `/etat` de l'écran) : voir sessions A à D. À comparer : 0.2.2 et 0.3.0, mêmes
modules, même séance.

## Coût Cloudflare (1 à 250 pilotes)

Tarifs officiels lus le 28/11/2026 (developers.cloudflare.com : Workers, D1, Durable Objects pricing).
Deux comptes distincts : **site** (`endurance-manager.app`, partagé avec esprit-canin) et **relais** (second compte,
partage en direct). Plan gratuit : Workers 100 000 requêtes/jour ; D1 5 M lignes lues et 100 000 écrites/jour ;
Durable Objects 100 000 requêtes/jour et 13 000 Go-s/jour, messages WebSocket entrants comptés 1 pour 20, sortants
gratuits. Payant (5 $/mois) : Durable Objects 1 M requêtes/mois puis 0,15 $/M, 400 000 Go-s puis 12,50 $/M Go-s.

**Ce que fait un pilote** (code lu dans `src/`) :
- Site : vérification de la liaison toutes les 30 min tant que SimHub tourne avec un module d'équipe (nouveau en 0.3.0,
  2 req/h, 3 lignes lues, au plus 1 écrite), vérification de mise à jour 1/h, 1 envoi par séance, 1 laissez-passer par
  connexion au relais, rapports si « Aide au développement ».
- Relais : 1 message par seconde en piste, plus 9 rapides par seconde quand un coéquipier regarde ; la salle écrit son
  état toutes les 30 s ; API WebSocket Hibernation (pas de durée facturée entre deux messages).

**Hypothèse de calcul** (à remplacer par les vrais chiffres du tableau de bord) : SimHub ouvert 4 h/jour, 2 h en piste,
regardé la moitié du temps, 3 séances/jour.

| Pilotes | Site, requêtes/jour | Relais, messages entrants/jour | Relais, requêtes facturées/jour (÷20) | Plan gratuit |
| --- | --- | --- | --- | --- |
| 1 | ≈ 20 | 39 600 | ≈ 2 000 | oui |
| 10 | ≈ 200 | 396 000 | ≈ 19 800 | oui |
| 50 | ≈ 1 000 | 1,98 M | ≈ 99 000 | à la limite du relais |
| 100 | ≈ 2 000 | 3,96 M | ≈ 198 000 | non pour le relais (≈ 5 $/mois + ≈ 0,8 $) |
| 250 | ≈ 5 000 | 9,9 M | ≈ 495 000 | non pour le relais (≈ 5 $/mois + ≈ 2,1 $ de requêtes) |

Le site reste très loin de ses limites (5 000 requêtes/jour pour 250 pilotes, dont 2 000 pour la vérification de
liaison). Le poste qui monte est le relais, et seulement quand quelqu'un regarde (les 9 messages rapides). La durée des
Durable Objects n'est pas chiffrée ici : elle dépend du temps de traitement par message, à lire dans le tableau de bord
du compte relais. **Aucun test de charge n'a été fait sur la production.**
