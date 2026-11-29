# Maquette Race Dash EM (0.4.0)

Maquette HTML/CSS/SVG autonome, 1280 × 750, données fictives clairement marquées « DÉMO ».

- `index.html` : comparateur. V1, V2 et V3 chargées en même temps, mêmes données, même tour fictif au même instant ;
  touche **V** ou boutons V1/V2/V3 pour passer de l'une à l'autre, aussi en plein écran (**F**).
- `v1.html` : version allégée après le premier retour de Nathan.
- `v2.html` : version après le second audit (relatif, silhouette, réglages, pédales, regen séparée).
- `v3.html` : V2 sans pédales, regen ni carto, avec rotary fixe (à la place du relatif) et pneus redessinés.

Touches : 1 à 0 et L = états, V = version, F = plein écran. Boutons : animation, objectifs équipe, nuit, unité de pression.

États : 1 course · 2 batterie basse + recharge · 3 stands avec limiteur · 4 voie des stands sans limiteur · 5 jaune S2 ·
6 bleu + pénalité · 7 rotary TC · 8 GT3 (sans hybride, ABS) · 9 LMP2 (sans VE ni hybride) · 0 données indisponibles ·
L passage de ligne. Captures dans `captures/` (`v1-…`, `v2-…`, `v3-…`).

Police Barlow / Barlow Condensed (SIL OFL 1.1, redistribuable). Conception, matrice et écarts avec le NeoSuperDash :
[docs/race-dash-conception.md](../../docs/race-dash-conception.md).
