# Consignes pour une IA (ChatGPT, Claude, Codex…)

Projet de Nathan. Répondre en **français**, court. Devise : « La simplicité, c'est la sophistication
suprême » : écran le plus simple, textes courts.

## Où travailler (toutes les sessions : PC, téléphone, cloud)

- **La seule source du plugin est ce dépôt GitHub, branche `main`.** Partir toujours de `main` à jour.
- **Jamais de travail ni de compilation dans les dossiers du PC de Nathan** : ce sont de vieilles copies
  (`Documents\Projets\dev\app-endurance-manager\connectors\simhub-plugin`, `dev\em-profils`,
  `REPRISE_SIMHUB_PC`). Même sur le PC, on passe par GitHub.
- La compilation et les tests se font dans la CI. Le zip à essayer est dans Releases, « Test PR #N ».
- Une PR vise toujours `main` (jamais la branche d'une autre PR, sauf demande de Nathan). Une fois fusionnée, sa
  branche est supprimée.
- Fusion dans `main` = Release GitHub, et la CI ouvre toute seule la PR du site (secret `SITE_TOKEN`). **Les pilotes ne
  l'ont qu'après cette PR fusionnée dans `dev` puis la mise en production du site** (étapes 3-4 de
  [`docs/publier.md`](docs/publier.md)) : le rappeler à Nathan après chaque Release.

## Base commune aux IA

- Lire [la méthode de travail commune](docs/ai-workflow.md), puis l'index et les documents utiles au sujet. Nathan ne code pas : il exprime ses besoins, échange par itérations, valide les propositions et teste ; l'agent prend en charge toute la réalisation technique.
- Consulter les PR ouvertes, leur diff et les résultats CI avant de reprendre un chantier. Ne pas écraser ni recommencer le travail d'un autre agent. Respecter la règle d'un seul chantier fonctionnel à la fois.
- Mettre à jour la documentation du module et les [décisions validées](docs/decisions.md) si nécessaire ; décrire les contrôles et leurs limites dans la PR. Aucun dialogue, attribution ou relance automatique entre IA.
- Ne pas demander ni ajouter de secrets ou d'accès de production pour les agents. Ne jamais fusionner dans `main` sans validation de Nathan.

## Avant de coder

- Lire [`docs/README.md`](docs/README.md) puis le fichier `docs/` du sujet.
- **Nouvelle fonction ou nouvel écran : proposer d'abord** (maquette dans `maquettes/`), coder après l'accord de Nathan.
  Petite correction : directement.
- Un seul chantier à la fois sur le plugin (une branche, une PR). Regarder les PR ouvertes avant de commencer.
- Dash, overlay, mur, écran ou maquette : direction commune avec le site, avec la particularité du plugin
  ([`docs/direction-artistique.md`](docs/direction-artistique.md), mode d'emploi dans
  [`.claude/skills/em-dash/SKILL.md`](.claude/skills/em-dash/SKILL.md) ; couleurs de `tools/charte/palette.txt`, contrôlées par la CI).

## Règles qui ne bougent pas

- **LMU seulement.** Jamais de règle ou d'usage iRacing (ex. le partage équitable des tours est la règle LMU Online).
- **Données brutes, aucun conseil** à l'écran.
- Le plugin marche **avec SimHub seul**. Le site est un module optionnel (« Avec mon équipe ») : aucun module « Pour
  moi » ne doit dépendre du site.
- **Ne pas changer le comportement** de la lecture LMU (`Live.cs`, `Telemetry.cs`, `LmuApi.cs`, `GameApi.cs`) ni des
  boutons de la black box (`Profiles.cs`, `CommandEngine.cs`) sans le dire clairement dans la PR : ils sont validés en piste.
- Moteur de commandes (Black box sur boutons) : son code est dans `src/commands/` (décompilé de l'ancien compagnon 0.5 le 23/11/2026), compilé en DLL à part `EnduranceManager.Commands.dll`, embarquée dans le plugin (`CommandEngine.cs`). Identité : uniquement « Endurance Manager » / « EM » ; les anciens noms ne vivent que dans `src/commands/Legacy/` et la migration (voir `docs/identite-em.md`, contrôle CI `tools/identite`). Garder sa logique de commandes (relire, vérifier, écrire, relire) : elle est validée en piste.
- Jamais de code copié de Strat Calculator (logiciel payant) ou d'un autre produit.
- Le format envoyé au site est un contrat : `shared/live.mjs` et `shared/combos.mjs` du dépôt
  [app-endurance-manager](https://github.com/boulangernathan1705-cmyk/app-endurance-manager). Un changement de format se
  fait des deux côtés, le site d'abord (voir [`docs/lien-avec-le-site.md`](docs/lien-avec-le-site.md)).
- Pas de barre de défilement horizontale ; textes d'explication réduits au minimum.
- Ne pas remonter `<Version>` sans raison : une version fusionnée dans `main` est publiée aux pilotes.

## Vérifier

- La CI (Windows) compile, lance `ApiCheck`, rejoue `tests/Replay` et les `enregistrements/`, photographie l'écran.
  Une PR doit être verte.
- `ApiCheck` signale tout appel SimHub jamais vérifié avec le vrai SimHub : le dire dans la PR, Nathan le teste.
- Dire comment c'est testé : rejeu, aperçu, ou SimHub réel (seul Nathan peut tester dans SimHub et LMU).
