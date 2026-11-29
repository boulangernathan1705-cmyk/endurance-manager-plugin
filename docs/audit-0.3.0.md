# Audit et consolidation 0.3.0 (28/11/2026)

Base : `feature/pilot-ux-onboarding` @ `4baae1a` (PR #29 intégrée). Branche de travail : `claude/project-thread-g3zivv`.
Détails : sécurité `securite-0.3.0.md`, mesures `benchmark-0.3.0.md`, essais sur PC `tests-manuels-0.3.0.md`.

Classes : **VALIDÉ** (preuve réelle) · **CORRIGÉ** (modifié et testé ici, sans SimHub/LMU) · **À TESTER SUR SIMHUB / LMU /
MATÉRIEL** · **BLOQUANT** · **NON APPLICABLE**.

## 1. État initial

0.3.0 en cours sur la PR #29 : écran web complet, FMT Companion intégré, profils, Stream Deck Racing. Compilation et
rejeu verts. Les défauts ci-dessous ont été confirmés en lisant le code et, quand c'était possible, mesurés
(`tests/Benchmark/resultats/avant-4baae1a-cloud-linux.*`).

## 2. Défauts confirmés

| Défaut | Preuve | Classe |
| --- | --- | --- |
| Mise à jour sans signature, source = domaine du code de liaison | lecture `Update.cs` | CORRIGÉ |
| Jeton permanent envoyé à l'URL du relais donnée par le serveur, redirections suivies | lecture `LiveShare.cs` | CORRIGÉ |
| « Connecté / vérifié » affiché sur une file vide, sans requête | benchmark : `reached=true`, 0 requête | CORRIGÉ |
| Code de liaison en clair dans les réglages SimHub | lecture `Settings` | CORRIGÉ (DPAPI) |
| Rapports envoyés avec le code actif au moment de l'envoi, pas celui de l'écriture ; secrets non masqués | lecture `Report.cs` | CORRIGÉ |
| Serveur local : clients lents gardent les connexions, corps de 200 Ko accepté, pas de clé pour la tablette | benchmark : 10 connexions ouvertes après 8 s, 200 | CORRIGÉ |
| Profils : une valeur illisible comptée comme réussie ; pas d'annulation au changement de voiture ; écriture non atomique | lecture `Profiles.cs` | CORRIGÉ |
| Recharge lue chaque seconde en piste alors que LMU ne la met à jour qu'au stand | benchmark : 3 600 appels/h | CORRIGÉ (42/h) |
| Écran : requêtes sans délai, double clic envoie deux fois, « Plus tard » marque le guide terminé, confirmations Stream Deck perdues à la fermeture | lecture `index.html` | CORRIGÉ |

## 3. Déjà corrigé avant cette intervention

Navigation des commandes à une seule requête en vol et cache (PR #29) ; séances conservées par liaison et envoi confirmé
avant suppression (`Sync.cs`) ; erreurs d'action visibles jusqu'à fermeture.

## 4. Corrections apportées

Voir les commits (point 17). En résumé : manifeste signé + sources fixes + canal + restauration ; vraie vérification de
la liaison (`LinkCheck.cs`) ; laissez-passer de relais seulement ; rapports isolés et nettoyés ; serveur local borné et
clé tablette ; profils `ProfileReach` + `SafeFile` ; recharge planifiée (`RegenSchedule`) ; code chiffré DPAPI.

## 5. Améliorations ergonomiques (CORRIGÉ · À TESTER SUR SIMHUB)

Accueil = vrai suivi de configuration gardé dans les réglages ; guide Plus tard / Terminer / Refaire ; filtres des
commandes ; détection Stream Deck ; aperçus réels des dashs ; résultat des profils ; mur avec adresses, QR local et
nouvelle clé ; historique des envois ; diagnostic copiable et anonymisé ; Mesure avancée ; canal et retour arrière.
Captures : artefact CI `ecran-et-benchmark-<commit>` et `maquettes/apercus-plugin/`.

## 6. Optimisations techniques

Recharge : 3 600 → 42 lectures/h (−66 % d'appels API LMU au total). Aucune fréquence de télémétrie réduite. Pas d'autre
optimisation : la boucle coûte 9 µs au P50, rien ne justifiait d'y toucher (mesure, pas supposition).

## 7. Fichiers modifiés

Nouveaux : `src/UpdateTrust.cs`, `LinkCheck.cs`, `LocalSecret.cs`, `SafeFile.cs`, `Setup.cs`, `Perf.cs`,
`src/ecran/dashs/*.jpg`, `tests/Benchmark/**`, `tests/Replay/Consolidation.cs`, `tests/ecran-navigateur.mjs`,
`tools/signature/*`. Modifiés : `Update.cs`, `Sync.cs`, `LiveShare.cs`, `Report.cs`, `WallServer.cs`, `Profiles.cs`,
`ProfileCommand.cs`, `GameApi.cs`, `Plugin.cs`, `ScreenApi.cs`, `SettingsControl.cs`, `src/ecran/index.html`,
`src/changements.json`, `.github/workflows/plugin.yml`, `tests/Replay/Program.cs`, csproj. Site : `scripts/build.mjs`.

## 8–9. Tests exécutés et résultats

| Test | Résultat |
| --- | --- |
| `tests/Replay -- controles` (16 groupes, dont 10 nouveaux) | VALIDÉ, tous OK (Linux .NET 8 ; net48 dans la CI Windows) |
| Compilation façade SimHub | OK, 0 erreur — ce n'est pas une validation matérielle |
| `tests/command-navigation.mjs` | OK |
| `tests/ecran-navigateur.mjs` (Chromium, 14 pages × 2 largeurs, délais, double clic, filtres, QR relu par jsQR, guide) | VALIDÉ, tous OK |
| Encodeur QR : 37 textes de 1 à 197 caractères, versions 1 à 10, relus par jsQR | VALIDÉ |
| Site `npm run check` avec la vérification du manifeste (manifeste juste servi, faux refusé) | VALIDÉ |
| Tests mordent : contrôle de version désactivé à la main → test de mise à jour en échec | VALIDÉ |

## 10. Benchmarks avant/après

Voir `benchmark-0.3.0.md` : boucle inchangée (bruit), appels API LMU −66 %, serveur local robuste (P99 parallèle
2,67 s → 0,20 s, 0 connexion lente restante). Mesures PC : À TESTER SUR SIMHUB.

## 11. Impact Cloudflare

Site : +2 requêtes/h/pilote (vérification de liaison), ≈ 5 000 req/jour à 250 pilotes, loin de la limite gratuite.
Relais : inchangé ; le plan gratuit tient jusqu'à ≈ 50 pilotes au profil supposé, au-delà ≈ 5 à 7 $/mois. Détail et
hypothèses dans `benchmark-0.3.0.md`.

## 12. Captures

Artefact `ecran-et-benchmark-<commit>` de la CI (Linux, faux plugin) et photos `maquettes/apercus-plugin/` (Windows,
vrai plugin) poussées par la CI sur la branche de la PR.

## 13. Risques résiduels

- **Mise à jour automatique coupée** tant que la clé de signature n'existe pas (installation manuelle). Voulu.
- Salle du relais par communauté, pas par équipage (site).
- Retour en 0.2.x : code de liaison à recoller.
- DLL FMT Companion 0.5 non auditée (source perdue).
- Limite par adresse du serveur local : un flot local bloque aussi l'écran (un logiciel local hostile peut de toute
  façon tout faire).
- Fonts des aperçus de dashs approchées (Bahnschrift absente sous Linux).

## 14. Compatibilité avec le site

Aucune route nouvelle : `/api/combos/plugin/status` existe déjà (main et dev). Le site doit servir `manifeste.json`
(PR du site, branche `claude/project-thread-g3zivv` → `dev`) ; sans lui, les plugins 0.3.0 installent à la main.

## 15. Compatibilité avec les anciennes installations

Réglages 0.2.x relus sans perte : `Code` en clair repris puis chiffré ; `Setup` absent = rien de confirmé ; ancien
`GuideDone` respecté ; profils lus via `SafeFile` (fichier abîmé mis de côté, `.bak` repris) ; rapports en vrac rangés
dans `sans-liaison`. Contrôles : `SafeFiles`, `SetupRules`. Sur un vrai PC : À TESTER SUR SIMHUB (session A).

## 16. Tests matériels nécessaires

Sessions A (installation, écran, migration), B (Hypercar), C (GT3), D (endurance 2 h+) : `tests-manuels-0.3.0.md`.

## 17–19. Commits, PR, ZIP bêta

Liste dans la PR du plugin ; ZIP « Test PR #N » dans les Releases (pré-version, jamais une version officielle).

## 20. Verdict

**Prête pour les essais sur PC, pas pour la production.** Rien de BLOQUANT dans le code testable ici. Avant la
production : sessions A à D réussies, clé de signature créée, PR du site fusionnée dans `dev`. La tenue sur 24 h reste
à démontrer (session D, puis une vraie endurance).

## Complément du 29/11/2026 : fiabiliser le benchmark

Première mesure réelle sur le PC de Nathan (référence `tests/Benchmark/resultats/pc-nathan-reference-53c7e97.*`),
SimHub ouvert sur un écran secondaire pendant la conduite.

| Point | Classe |
| --- | --- |
| Lecture du jeu : P99 0,5 ms, ≈ 9,8 Hz | VALIDÉ (PC) — moteur inchangé |
| `/etat` à 56 ms en moyenne | À TESTER SUR SIMHUB — cause non démontrée (plugin, SimHub, WebView2, fil graphique, LMU) |
| Arrêt de la mesure qui ne figeait pas tout | CORRIGÉ (instantané unique, horloge monotone, contrôle) |
| Centiles imprécis (< 0,25 ms, > 100 ms) | CORRIGÉ (±2 % de 1 µs à 60 s, contrôle) |
| CPU, mémoire, GC, WebView2, fréquence, réseau, écran par page | CORRIGÉ (instrumentation, `docs/benchmark-0.3.0.md`) |
| Images du partage sans limite dans un message rapide non envoyé | CORRIGÉ (60 au plus, les plus récentes ; contrôle `LiveQueues`) |
| Doc qui annonçait un retour automatique après une DLL inattendue | CORRIGÉ (le retour est manuel, la doc le dit) |
| Recharge au démarrage en piste | VÉRIFIÉ : « pas encore lue » jusqu'au prochain stand, jamais inventée ; lectures au stand seulement (≈ 42/h) |
| Coût du plugin et origine des lenteurs | À TESTER SUR SIMHUB — benchmark comparatif A à I (`tests-manuels-0.3.0.md`) |
| FPS et temps d'image | À TESTER SUR MATÉRIEL — PresentMon + `Analyser-FPS.ps1` |
