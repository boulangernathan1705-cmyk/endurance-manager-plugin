Lire `AGENTS.md` (consignes, dont « Où travailler ») puis `docs/README.md`. Réponses à Nathan en français, courtes.

En bref : tout passe par GitHub (branche → PR vers `main` → CI verte → zip « Test PR #N » dans Releases → Nathan
fusionne → Release). Jamais de compilation ni de modification dans les dossiers du PC de Nathan.

## Skills de design (`.claude/skills/`, mêmes copies que le dépôt du site)

- `em-dash` (propre au plugin) : la direction artistique du plugin (base commune avec le site + « le cockpit », voir
  `docs/direction-artistique.md`) pour les dashs Dash Studio, le mur et l'écran, et les contrôles avant une PR.
- `impeccable` (Apache 2.0, copie de pbakaus/impeccable 4.12.1) : `/impeccable audit|critique|polish|…` pour revoir ou
  améliorer une interface (pages web du mur, maquettes, écrans du plugin). Ses agents sont dans `.claude/agents/impeccable-*`.
  Le hook automatique n'est pas activé.
- `fluid-functionalism` (MIT, copie de mickadesign/fluid-functionalism) : prévu pour React + shadcn. Le plugin n'a pas
  React : n'en garder que les règles de mouvement (`references/custom-motion.md`).
- Ce sont des copies : ne pas les modifier, les remplacer par la nouvelle version pour mettre à jour.
