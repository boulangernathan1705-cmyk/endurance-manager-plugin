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

**Conditions** : la fenêtre principale de SimHub était ouverte sur un écran secondaire pendant que Nathan roulait
(écran principal ultrawide 3440 × 1440 à 120 Hz, plusieurs écrans secondaires, dash 7 pouces, Stream Deck ;
5800X3D, RX 6950 XT, 32 Go, Windows 11). Nathan a déjà vu des pertes de fluidité avec LMU, des overlays et plusieurs
écrans.

**Limites de cette mesure** (outil 0.3.0 `53c7e97`) :
- CPU, mémoire et GC sont ceux de **SimHub entier** (tous ses plugins, dashs et écrans), pas du plugin.
- Centiles par pas de 0,25 ms, et tout ce qui dépasse 100 ms dans une seule classe : « P99 0,25 ms » pour le partage
  rapide alors que son maximum est 0,039 ms ; « P99 193,6 ms » pour `/etat` est en fait le maximum.
- `/etat` mesurait tout : attente du fil de SimHub, disque, construction ; rien ne séparait les pages.
- L'arrêt ne figeait pas la durée, le CPU, la mémoire ni le GC (d'où 419 s dans l'export et 846 s à l'écran).
- Le temps passé en piste n'était pas mesuré : 9,8 Hz = 4 098 lectures / 419 s, approximation.

Ce qu'on peut dire : la lecture du jeu est rapide (P99 0,5 ms, objectif < 2 ms). **Rien ne démontre** que les 56 ms
de `/etat` viennent du plugin : ce peut être le plugin, SimHub, WebView2, l'attente du fil graphique ou la
concurrence avec LMU. À mesurer avec le benchmark comparatif (`docs/tests-manuels-0.3.0.md`).

## Mesure avancée détaillée (29/11/2026, après la référence)

Détail de l'outil et de sa précision : `tests/Benchmark/README.md` (section Mesure avancée). En résumé :

- **Arrêt** : un seul instantané figé (horloge monotone), identique pour la page, le JSON et le CSV, tout de suite ou
  dix minutes après. Start / Stop / State / Export / Reset sûrs en même temps (contrôle de concurrence).
- **Centiles** : min, moyenne, P50, P90, P95, P99, max ; ±2 % de 1 µs à 60 s ; jamais hors du min / max mesurés.
- **SimHub entier** : CPU moyen, P95, P99, max (échantillons de 5 s) et temps CPU total ; mémoire privée (début,
  fin, min, moyenne, max, Mo/h), working set, mémoire .NET, fils, poignées ; GC 0/1/2, total, par minute ; tendance
  minute par minute dans l'export.
- **WebView2 de SimHub** : nombre de processus, CPU, mémoire privée.
- **Plugin** : temps mesuré (pas du CPU) et CPU propre du fil de lecture (Windows).
- **Télémétrie** : temps LMU fermé / menus / en piste / lecture coupée ; lectures principales et rapides ; fréquence
  réelle sur le seul temps de lecture active (intervalles < 1 s) ; intervalles P50 à P99 ; retards > 200 ms (> 100 ms
  mur regardé) et arrêts > 1 s. La pause de LMU n'est pas détectable de façon fiable : comptée « en piste ».
- **Écran** : `/etat` par page et par sorte (léger, bb=1, bb=1 avec la liste, dash=1, deck=1, diagnostic détaillé) ;
  réception, construction (`8d`–`8o` : liaison, disque des files, états, notes de version, suivi, détection Stream
  Deck, mesure, dashs, valeurs Stream Deck, commandes FMT, sauvegardes, profils), JSON, envoi ; FMT : attente du fil
  de SimHub (`9a`), exécution (`9b`/`9c`), liste des commandes et boutons du Control Mapper (`9d`), état LMU et
  vérifications (`9e`) ; côté page : temps de rendu, reconstructions, temps jusqu'à l'image suivante (WebView2) ;
  état de la fenêtre SimHub (premier plan, ouverte, réduite) et de l'écran du plugin (affiché ou non), requêtes faites
  fenêtre réduite ou page masquée.
- **Réseau** : API LMU, site, relais (voir README). Les deux comptes Cloudflare restent séparés : site (requêtes
  « Site ») et relais (« Partage »). Octets utiles seulement : sans en-têtes HTTP/WebSocket ni chiffrement.
- **Contexte** : scénario, version, voiture, circuit, séance, modules (et leurs changements avec l'heure). Aucun code
  ni nom (texte passé par `Report.Clean`).

### Coût de l'outil

| Situation | Ce qui tourne | Coût |
| --- | --- | --- |
| Mesure coupée | une lecture de booléen par point de mesure | 0 octet alloué sur 100 000 appels (contrôle `PerfRules`) |
| Mesure allumée, fenêtre fermée | minuteur 1 s, lecture du processus toutes les 5 s, WebView2 toutes les 10 s | affiché par l'outil : « Coût de la mesure » (ms/s) |
| Allumée, écran visible | + `ui=` dans chaque `/etat` (temps de rendu) | idem |
| Allumée, page Mesure avancée ouverte | + l'état de la mesure dans chaque `/etat` (partie `8j`) | idem, `8j` à part |

Le coût n'a pas été mesuré sur le PC de Nathan : il le sera à la prochaine mesure (il est dans l'export).

### Optimisations

Aucune nouvelle. Déjà faites, avec une cause trouvée dans le code (pas encore confirmée par une mesure PC) : la liste
des commandes FMT relue seulement sur la page Commandes (`b810e84`), le dossier des rapports compté une fois par
lecture. Le reste attend les mesures A à I.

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

## Mesure B du 29/11/2026 (PC de Nathan, bêta 0.4.0 3c4b020, page Diagnostic affichée, 16 min)

Démontré par la mesure :
- Boucle télémétrique : 9,79 Hz, aucun retard ni arrêt, 0,14 ms par lecture. Rien à faire.
- Le plugin mesure 31,8 ms par seconde (2,7 % du CPU de SimHub) ; l'écran `/etat` en fait 96 %.
- `9c` (FMT sur le fil de SimHub) : médiane 0,3 ms mais P95 89 ms, environ une requête sur dix. Cause, lue dans le
  code : `StreamDeckRoles()` de FMT companion relit tous les profils Stream Deck sur le disque toutes les 15 s, alors
  que la page n'en a besoin que pour la liste des commandes. Corrigé : lu seulement avec la liste.

Probable, à démontrer :
- `8a` a un plancher de ~35 ms (même LMU fermé, scénario A) que les parties `8d`–`8o` n'expliquent pas (12 ms).
  Piste : l'adresse réseau du mur (`NetworkUrl`, toutes les cartes réseau de Windows), demandée deux fois par
  lecture. Mesurée maintenant à part (`8p`, une seule fois par lecture) avec l'assemblage de la réponse (`8q`).

À mesurer : F (sans plugin) pour savoir d'où viennent les 7,4 % de SimHub et les 1 740 GC par minute ; C et D pour
la part de l'écran affiché. La mémoire privée de SimHub monte de 200 Mo les 2 premières minutes puis reste stable :
le chiffre « par heure » (calculé du début à la fin) l'exagère.


## Référence interface 0.4.2 — 02/12/2026 (PC pilote, 51e7896)

LMU fermé, tous les modules habituels activés, deux exports Mesure avancée A/B transmis par le pilote. Mesures courtes, pas d'essai à froid ni de stabilité longue ; CPU/RAM WebView2 incluent l'ensemble de SimHub.

| Indicateur | A-Accueil (104 s) | B-Navigation (80 s) |
| --- | ---: | ---: |
| Requêtes /etat | 71 (64 accueil léger) | 62 |
| Accueil léger, moyenne | 9,962 ms | 10,98 ms |
| Recherche adresse réseau (8p), moyenne | 7,77 ms | 7,886 ms |
| Lecture files et rapports (8e), moyenne | 0,869 ms | 0,865 ms |
| Lecture complète FMT sur dispatcher (9b), max | non mesurée | 103,2 ms (3 lectures) |
| Control Mapper (9d), max | non mesuré | 0,927 ms |
| Attente dispatcher (9a), max | 0,137 ms | 0,162 ms |
| Calcul du rendu, moyenne | 0,197 ms | 0,625 ms |

Le pic FMT est compatible avec le scan de manifestes Stream Deck, mais le benchmark initial ne le mesure pas séparément. La PR de réactivité ajoute 9f, déplace le scan hors dispatcher et mémorise l'adresse IP et les notes de version. Répéter A/B avec la même configuration et des durées comparables ; vérifier que 8p est quasi nul hors invalidation/expiration et que 9b ne présente plus le pic, que 9f rend visible le coût du scan et que les associations et QR restent corrects. Ne pas comparer un maximum de trois échantillons comme un centile robuste. En piste, vérifier absence de régression lors d'un essai réel. Aucun gain post-correction n'est encore mesuré.

## 03/12/2026 — optimisation 0.4.3 test (#49)
Collecte sur worker dédié borné, serveur HTTP avec workers réutilisables et en-têtes tamponnés (mêmes limites de connexions et délais), JSON /traffic partagé entre lecteurs d'une même trame, champ scoring local mémorisé par ET (entrées pilote toujours lues à 10 Hz), liste temporaire rotary réutilisée, état profils/sauvegardes demandé selon la page, bloc prochain arrêt mis à jour en place avec calcul de taille si nécessaire. Mesurer sur le PC les compteurs Mur · threads serveur créés, /traffic, collecte (temps producteur, trames ignorées), CPU SimHub et WebView2, avant/après, en piste avec 40+ voitures, collecte active et inactive. Pas de baisse de cadence, pas de changement de contrat serveur/site ni commandes LMU. Les résultats PC restent à mesurer.

Le même instantané de classement et voiture est réutilisé quand partage et mur local sont actifs simultanément ; projection locale sans carte ni coordonnées du contrat réseau. Profil du meilleur tour calculé uniquement quand la trace terminée change. Métadonnées de réflexion et associations répétées mises en cache pour la page Commandes (pas les écritures ni la logique FMT). Compteurs des files disque à 5 s, invalidés au changement de code et après demande utilisateur ; détails de collecte et profils selon page. Instrumentation distincte du worker de collecte, de DataUpdate FMT et du secours batterie. Le benchmark de rejeu utilise désormais le chemin partagé. Les nombres d'allocations d'avant ne sont pas un résultat post-correction.

Animations : forme SVG des bretelles conservée et déplacée par translation, recalcul seulement si l'échelle/géométrie change ; géométrie secteurs/stands calculée une fois par image ; fréquence d'interpolation inchangée. Configuration auto des écrans mémorisée par référence, minuteur modifié seulement si l'intervalle change. Positions rapides du partage réutilisées sur un scoring identique, message et entrées conservés. Réutilisation des collections de suivi des passages, recherche de famille sans conversion de casse allouée. Les lectures mémoire supplémentaires complètes sont volontairement conservées : elles alimentent également la calibration du rayon des roues.

## 0.4.4 — tests guidés
Scénarios A/B 2 min, C/D/E/H 5 min, F 10 min, G 60 min. Préparation 10 s, arrêt monotone indépendant de l'écran, ZIP local automatique JSON/CSV + diagnostic nettoyé + identité du build. Historique local, export groupé ; aucun envoi réseau. Les essais manuels et outils externes restent disponibles. Les tests courts ne mesurent pas une fuite mémoire à long terme ; pas de FPS sans outil externe. En cas d'échec de sauvegarde, le résultat reste en mémoire et bloque le prochain test jusqu'à réessai. Comparer les mêmes conditions C/D.
