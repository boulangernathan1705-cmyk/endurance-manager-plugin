# Maquette Race Dash EM (0.4.0)

Maquette HTML/CSS/SVG autonome, 1280 × 750, données fictives clairement marquées « DÉMO ». Ouvrir `index.html`
(Barlow Condensed depuis Google Fonts ; repli Bahnschrift/Arial Narrow).

Touches : 1 à 0 et L = états, F = plein écran. Boutons : animation des données rapides, objectifs équipe, nuit, unité de
pression.

États : 1 course · 2 batterie basse + recharge · 3 stands avec limiteur · 4 voie des stands sans limiteur · 5 jaune S2 ·
6 bleu + pénalité · 7 rotary TC · 8 GT3 (sans hybride, ABS) · 9 LMP2 (sans VE ni hybride) · 0 données indisponibles ·
L passage de ligne. Captures dans `captures/`.

Le code de rendu (DOM construit une fois, mise à jour par clé seulement si la valeur change) préfigure le moteur
réel. Conception, matrice et décisions : [docs/race-dash-conception.md](../../docs/race-dash-conception.md).
