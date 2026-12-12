# Direction artistique : le site et le plugin

Choix de Nathan (12/12/2026) : **une direction commune, avec la particularité de chacun**. Le site et le plugin se
reconnaissent comme une même famille, sans porter le même habit. Le site sert à organiser, hors course ; le plugin sert
à rouler, d'un coup d'œil.

Chartes lisibles dans Claude (polices, couleurs, composants) :
- Site : https://claude.ai/artifact/5RsWTH6o2GyTR8rwVRHzpM
- Plugin : https://claude.ai/artifact/4tr5odXTWD9byq6AVNpGzg

## La base commune (site et plugin)

- Thème sombre unique, pas de mode clair. Fond presque noir, panneaux posés dessus, filets fins.
- Une couleur = un sens, jamais un décor. Vert, ambre, rouge = un état.
- Une couleur par type de course (LMU, iRacing, Event…), la même partout.
- Données brutes, aucun conseil à l'écran. Textes courts, français, tutoiement.
- Nom « Endurance Manager » (« EM » en court) et le même logo.
- Grille de 4 px.
- Couleurs de la base : section « Commun » de `tools/charte/palette.txt`, copiées de `styles/tokens.css` du site.

## La particularité du site : « le stand de nuit »

Référence : `styles/tokens.css` et `DESIGN.md` du dépôt `app-endurance-manager`.

- Accent de la communauté : cyan par défaut, remplacé par la couleur de chaque club sur son sous-domaine.
- Arial très gras pour noms et heures ; Barlow Condensed pour les chronos.
- Cartes aux coins doux, dégradé léger teinté par le type de course, bannière de communauté.
- Densité d'un outil d'organisation : la semaine, les inscriptions, les équipages.

## La particularité du plugin : « le cockpit »

Référence : ce document, `tools/charte/palette.txt` (sections « Plugin ») et la charte Plugin dans Claude.

- **Écran du plugin dans SimHub** : la base commune (`src/Theme.cs`, cyan EM fixe : le plugin n'a pas de couleur de
  communauté), avec les titres en Chakra Petch et les chiffres en JetBrains Mono.
- **Surfaces de course** (mur des stands, dashs, overlays) : la palette cockpit du mur (`src/mur/pit-wall.css`) : fond
  bleu nuit, cartes encadrées avec barre de titre, coins de 8 px, couleurs vives pour ce qui compte.
- **Code performance** : violet = meilleur, vert = mieux, rouge = moins bien, jaune = attention, orange = au stand,
  gris = absent ou non lu. Une couleur par pilote, la moyenne de l'équipe en blanc, le meilleur en violet
  (`docs/decisions.md`).
- **Lisibilité en roulant** : gros chiffres, peu de mots, rien qui clignote pour décorer.
- **Polices** : Chakra Petch (mots) et JetBrains Mono (chiffres) sur les pages web du plugin. Dans Dash Studio, seules
  les polices installées chez le pilote marchent : Bahnschrift aujourd'hui (livrée avec Windows), à confirmer par Nathan.

## Écarts connus dans le plugin (à résorber, pas à copier)

Chacun dans son propre chantier, avec aperçu avant/après :

- Mur récent (`src/mur/index.html`) : couleurs écrites en dur (`#94A3B8`, `#FACC15`, `#22D3EE`…, environ 260) au lieu
  des variables `--pw-*` de `pit-wall.css`.
- Dashs Bandeau et Colonne (`src/Dashes.cs`) : leurs propres bleus (`#0F151E`, `#253140`, `#4B9FFF`…) au lieu de la
  palette cockpit.
- Dash Black box (`src/BlackBoxDash.cs`) : gris bleutés à part (`#21242E`, `#8A909C`…).
- Écran web (`src/ecran/index.html`) : cyan `#59D3D8` au lieu du cyan commun `#52D3D8`, deux jeux de couleurs.
- Violet du meilleur : `#C084FC` dans les overlays (`src/Practice.cs`), `#D500F9` sur le mur.

## Contrôle

`tools/charte/couleurs-hors-charte.py` (CI) compte les couleurs écrites en dur dans `src/` absentes de la base commune
et des palettes du plugin. Le nombre ne peut que baisser. Une nouvelle couleur s'ajoute d'abord ici (et au site si
elle est commune), puis dans `palette.txt`.
