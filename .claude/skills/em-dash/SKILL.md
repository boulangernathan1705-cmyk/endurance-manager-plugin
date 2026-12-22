---
name: em-dash
description: Direction artistique du plugin Endurance Manager (base commune avec le site + « le cockpit ») pour les dashs et overlays Dash Studio, le mur des stands, l'écran du plugin et tout visuel. À lire avant de créer ou modifier un dash (Dashes.cs, BlackBoxDash.cs), une page du mur ou de l'écran, une maquette ou une couleur.
---

# Dashs et visuels du plugin

Pour toute IA (Claude, ChatGPT, Codex). Consignes générales dans `AGENTS.md` : nouvelle fonction ou nouvel écran →
maquette d'abord dans `maquettes/`, code après l'accord de Nathan.

## La règle : une direction commune, chacun sa particularité

Le site et le plugin sont de la même famille, sans le même habit. Référence : `docs/direction-artistique.md` (commun,
particularité du plugin, écarts connus). Ne pas copier le site tel quel dans le plugin, ni l'inverse.

- Charte du plugin, lisible (couleurs, polices, composants, section Dash Studio) :
  https://claude.ai/artifact/4tr5odXTWD9byq6AVNpGzg (« Endurance Manager · Plugin »). Une maquette Design dans Claude
  part de celle-ci.
- Charte du site, pour la base commune : https://claude.ai/artifact/5RsWTH6o2GyTR8rwVRHzpM (« Endurance Manager ·
  Site »), source `styles/tokens.css` du dépôt `app-endurance-manager`.
- Couleurs permises : `tools/charte/palette.txt` (Commun, Plugin · cockpit, Plugin · pilotes).

## Où va quoi

- **Écran du plugin dans SimHub** : base commune via `src/Theme.cs` (Card, Kicker, Primary…), cyan EM fixe ; titres
  en Chakra Petch, chiffres en JetBrains Mono. Ne pas redéfinir de couleurs.
- **Mur, dashs, overlays** : palette cockpit (`--pw-*` de `src/mur/pit-wall.css`) : fond `pw-bg`, cartes `pw-card`
  avec barre de titre en capitales, cases `pw-inset`, cadres `pw-line`, coins 8 (cases 6).
- **Code performance**, partout pareil : violet meilleur, vert mieux, rouge moins bien, jaune attention, orange au
  stand, gris absent ou non lu ; cyan = notre voiture. Une couleur par pilote, moyenne de l'équipe en blanc.
- Commun : thème sombre, une couleur = un sens, couleur fixe par type de course, données brutes sans conseil, textes
  courts en français, grille de 4 px.

## Dash Studio

- Couleurs `#AARRGGBB` : `#FF` + couleur de la palette pour du plein ; l'opacité est libre (fond d'état ~`#12`, cadre
  ~`#66`), la couleur non. `#00000000` = transparent.
- Pixels absolus. Seules les polices installées chez le pilote marchent : Bahnschrift (Windows, choix de Nathan du
  12/12/2026), Arial en appoint. Ne pas livrer d'autre police aux pilotes.
- Formules : JavaScript dès qu'il faut une variable ; `return` obligatoire ; `$prop('…')`. Les formules sont isolées :
  une valeur partagée ou une couleur calculée passe par une propriété du plugin (préférée à une formule).
- Propriétés : `EnduranceManagerPlugin.*`, noms canoniques dans `src/PluginPropertyNames.cs`.
- Dashs livrés générés en C# : `src/Dashes.cs` (Bandeau, Colonne ; aides `Label`, `Box`, `Shade`, `Bind`) et
  `src/BlackBoxDash.cs`. Le plugin les écrit dans `DashTemplates` et laisse tel quel un dash modifié par le pilote.
- Limites : `docs/limites-simhub.md`.

## Vérifier avant la PR

1. `python3 tools/charte/couleurs-hors-charte.py` (CI) : le nombre de couleurs hors palette ne peut que baisser ;
   `--liste` les montre. Nouvelle couleur : d'abord dans `docs/direction-artistique.md` (et au site si elle est
   commune), puis dans `palette.txt`.
2. Aperçu d'un dash : `dotnet run --project tests/Replay -c Release -- dashs <dossier>` puis
   `node tests/dash-render.mjs <éléments.json> <valeurs.json> <sortie.html> --png <sortie.png>`
   (`docs/tests-et-ci.md`). Les images de `src/ecran/dashs/` se refont quand un dash change.
3. Écran et mur : photos de la CI (`maquettes/apercus-plugin/`, artefact `ecran-et-benchmark-*`).
4. Revue d'interface : skill `impeccable` (`/impeccable critique` ou `audit`).
5. Dans la PR : ce qui a été vu en aperçu, et ce que seul Nathan peut tester dans le vrai SimHub.
