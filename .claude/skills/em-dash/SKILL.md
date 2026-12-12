---
name: em-dash
description: Charte Endurance Manager pour les dashs et overlays Dash Studio, le mur des stands, l'écran du plugin et tout visuel. À lire avant de créer ou modifier un dash (Dashes.cs, BlackBoxDash.cs), une page du mur ou de l'écran, une maquette ou une couleur.
---

# Dashs et visuels Endurance Manager

Pour toute IA (Claude, ChatGPT, Codex). Les consignes générales restent dans `AGENTS.md` : nouvelle fonction ou nouvel
écran → maquette d'abord dans `maquettes/`, code après l'accord de Nathan.

## La charte

- Source : `styles/tokens.css` du site (`app-endurance-manager`), décrite dans son `DESIGN.md` (« le stand de nuit »).
- Copie pour le plugin : `tools/charte/palette.txt` (les couleurs, nom → valeur).
- Version lisible, avec polices, composants et une section Dash Studio :
  https://claude.ai/artifact/5RsWTH6o2GyTR8rwVRHzpM (artefact « Endurance Manager » de Nathan ; dans Claude, une
  maquette Design prend cette charte).
- Écran du plugin en WPF : `src/Theme.cs` applique déjà la charte. S'en servir (Card, Kicker, Primary…), ne pas
  redéfinir de couleurs.

## Règles qui ne bougent pas

- Thème sombre unique. Fond `bg`, tuiles `panel`, filets 1 px `border`. Pas d'ombre sur une tuile au repos.
- Une couleur = un sens. `accent` (cyan) = action, actif, focus. `ok` / `warn` / `danger` = un état, jamais un décor
  ni un titre. Un type de course garde sa couleur `kind-*`.
- Texte : `text`, `text-strong` pour les gros chiffres, `muted` pour libellés et unités, `faint` seulement pour le
  désactivé.
- Chiffres en condensé, libellés en petites capitales grasses (`label`, 11,5 px, 800, espacement 0,12 em).
- Grille de 4 px : 8 entre tuiles, 12 dans une tuile. Coins de tuile 10 px. Un état se dit par la couleur du texte ou un
  liseré de 3 px, pas par un aplat clignotant.
- Données brutes, aucun conseil à l'écran. Textes courts, français, tutoiement.

## Dash Studio

- Couleurs au format `#AARRGGBB` : `#FF` + la couleur de la charte pour du plein, `#2B` pour une teinte d'état à 17 %,
  `#00000000` pour transparent. L'opacité est libre, la couleur doit venir de `palette.txt`.
- Pixels absolus. Polices installées chez le pilote seulement : Arial pour le texte. Chiffres : la charte dit Barlow
  Condensed ; les dashs actuels utilisent Bahnschrift (livrée avec Windows). Ne pas changer de police sans l'accord de
  Nathan.
- Formules : JavaScript dès qu'il faut une variable ; `return` obligatoire ; `$prop('…')` pour lire. Les formules ne
  se parlent pas : une valeur partagée ou une couleur calculée passe par une propriété du plugin (préférée à une
  formule dans le dash).
- Propriétés du plugin : `EnduranceManagerPlugin.*` ; noms canoniques dans `src/PluginPropertyNames.cs`.
- Les dashs livrés sont générés en C# : `src/Dashes.cs` (Bandeau, Colonne ; aides `Label`, `Box`, `Shade`, `Bind`) et
  `src/BlackBoxDash.cs`. Le plugin les écrit dans `DashTemplates` et laisse tel quel un dash modifié par le pilote.
- Limites de Dash Studio : `docs/limites-simhub.md`.

## Vérifier avant la PR

1. Couleurs : `python3 tools/charte/couleurs-hors-charte.py` (CI, job « écran dans le navigateur »). Le nombre de
   couleurs hors charte ne peut que baisser ; `--liste` les montre. Nouvelle couleur : d'abord dans `tokens.css` du
   site, puis dans `palette.txt`.
2. Aperçu d'un dash : `dotnet run --project tests/Replay -c Release -- dashs <dossier>` puis
   `node tests/dash-render.mjs <éléments.json> <valeurs.json> <sortie.html> --png <sortie.png>` (voir
   `docs/tests-et-ci.md`). Les images de `src/ecran/dashs/` se refont quand un dash change.
3. Écran et mur : les photos de la CI (`maquettes/apercus-plugin/`, artefact `ecran-et-benchmark-*`).
4. Revue d'interface : skill `impeccable` (`/impeccable critique` ou `audit`).
5. Dans la PR : dire ce qui a été vu en aperçu et ce que seul Nathan peut tester dans le vrai SimHub (Dash Studio,
   overlays).
