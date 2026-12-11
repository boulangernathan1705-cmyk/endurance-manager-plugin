# Mur des stands

Deux murs, mêmes règles de calcul :

| | Mur des stands (Pour moi) | Mur des stands équipages (Avec mon équipe) |
| --- | --- | --- |
| Où | Fenêtre ouverte par le plugin (« Ouvrir le mur ») et tablette sur le wifi : page `src/mur/index.html` servie par `WallServer.cs`, port 8686 | Page « Mur des stands » du site (`mur.html`), PC et téléphone |
| Données | Ce PC seul : `LocalRoom.cs` refait le salon du site en C# | Le plugin envoie au site (`LiveShare.cs`), un salon Cloudflare Durable Object par équipe |
| Fichiers | `Wall.cs`, `WallServer.cs`, `src/mur/`, `LocalRoom.cs` (ancien dash Dash Studio retiré en 0.5) | `LiveShare.cs` ; côté site `server/live.mjs`, `shared/live.mjs`, `front/pit-wall.mjs` |

Le rejeu vérifie que le mur solo est identique au mur passé par le salon du site (voir [tests-et-ci.md](tests-et-ci.md)).

## La fenêtre du mur (22/11/2026)

Plus de Dash Studio. Le plugin sert la page du mur (rangée dans la DLL) sur ce PC et sur le wifi :
- « Ouvrir le mur » lance Edge (sinon Chrome, sinon le navigateur par défaut) en mode application, sans barre, avec son
  propre profil (`%LOCALAPPDATA%\EnduranceManager\Combos\fenetre-mur`). La page renvoie sa place et sa taille
  (`/place`, seulement depuis ce PC) : la fenêtre se rouvre au même endroit. « Plein écran » ajoute `--start-fullscreen`.
- Tablette ou téléphone sur le même réseau : l'adresse affichée sur l'onglet (`http://<IP du PC>:8686/`). Windows
  demande une fois d'autoriser SimHub dans le pare-feu.
- La page lit `/vue` quatre fois par seconde (`{ vue: WallView, profil }`), rien quand elle est cachée. Le mur complet
  change une fois par seconde (Wall.cs), les entrées à chaque lecture du jeu.
- Disposition fixe 2560 × 1440 réduite à la taille de la fenêtre en gardant ses proportions, jamais réarrangée
  (Nathan). Maquette : `maquettes/mur-fenetre/`.
- Le rejeu vérifie que `/vue` répond avec le mur du rejeu et l'écrit dans `<séance>.vue.json`.

## Le dash SimHub validé (18/11/2026)

Maquette : `maquettes/mur-simhub/maquette-mur-simhub.html` (+ `.png`, `-alertes.png`), direction artistique du mur du
site (`pit-wall.css` : Chakra Petch pour les mots, JetBrains Mono pour les chiffres, fond `#0a0c10`, cartes `#131722`,
accent cyan `#00e5ff`, catégories hyper `#ff3366`, LMP2 `#2f8cff`, GT3 `#ffab00`).

Disposition de Nathan :
- Bande du haut complète : delta, secteurs, dernier/meilleur, position, temps et tours restants, météo.
- Classement de **notre catégorie seulement** (pos, n°, pilote·voiture, devant, leader, dernier, gomme des 4 pneus,
  tours du relais, colonne stands : AUX STANDS puis SORTIE n/3 pendant 3 tours).
- À côté : pneus (usure, température, frein, pression ; usure par tour moyenne 5 + dernier) et dégâts sur le dessin de
  la voiture vue de dessus.
- Colonne de droite : réglages (TC, TC cut, ABS, répartition, map moteur, régén, batterie).
- Bandeau rythme perso, puis piste à plat sur une ligne (notre voiture au centre, plus grosse).
- En bas : relatif (3 devant, 3 derrière), conso (carburant ET énergie : /tour, /5 tours, depuis le début du relais,
  ratio, tours restants), entrées (pédales, plus larges que hautes).
- Alertes : énergie/carburant < 2 tours, zone de dégâts en rouge, pneu < 30 % orange < 15 % rouge, réglage à changer en
  cyan. Seul le cadre clignote.

## Deux versions du dash

- `main` (2.6.0) : `WallDash.cs` dessine le dash en C# d'après la maquette, `WallProperties.cs` liste les propriétés.
- Ancienne branche `mur-dash-maquette` (supprimée le 23/11/2026, dernier commit `48531fc`, PR #2 fermée) : la refonte faite juste après le refus du premier dash (« c'est pas du tout la
  maquette ») : `dash/mur.html` = la maquette avec des attributs `data-*`, `node dash/build.mjs` la lit dans Chromium et
  écrit les éléments Dash Studio (`dash/mur.json`, incorporé à la DLL), polices du site installées pour l'utilisateur.
  Elle n'a jamais été fusionnée avec la 2.6.0 (conflits dans `Wall.cs`, `WallDash.cs`, `Plugin.cs`).
- Rien des deux n'est vérifié dans le vrai Dash Studio. Voir aussi la piste « page web locale » dans
  [limites-simhub.md](limites-simhub.md).

## Données lues (rappel)

Pour chaque voiture : gomme par roue (mémoire LMU, roue de télémétrie à t+848+i×260 : `OptimalTemp` @236,
`CompoundIndex` @240, `CompoundType` @241), état des stands (API `watch/standings` : `pitState`, `pitting`,
`pitstops`). Chrono d'arrêt, tours de sortie, tour optimal/prévu, chocs, blocages : calculés par le plugin
(`Computed.cs`). Lectures fausses retirées en 2.5 : « SoC » @772, écarts de place @788/792, estimation du tour @472.

## Mur pilote V9.1 (01/12/2026)

- Cadres fixes 1920 × 1080; classement lisible depuis le cockpit : lignes 42 px, noms 21 px, modèles 15 px, gommes 17 px, colonnes conservées. Pneumatiques et relatif agrandis sans changer les sources LMU / Black Box. Le prochain arrêt affiche les quatre roues séparément si disponibles et compacte les réglages identiques; défilement de secours pour les données exceptionnellement longues.
- Trafic local : même flux /traffic 10 Hz. Positions absolues interpolées au même instant du jeu avec réserve de 180 ms, correction graduelle d'horloge, extrapolation bornée à 80 ms, arrêt sur données périmées, calcul circulaire du tour. Catégorie pilote au milieu, autres niveaux stables. Distances rafraîchies au plus à 10 Hz.
- La voie des stands n'occupe plus artificiellement tout le tour. À défaut de bornes officielles confirmées, les transitions inPits cohérentes donnent des bornes **estimées** après deux observations concordantes par borne. Projection circulaire et clipping au zoom. Aucune bande si les bornes sont inconnues. L'estimation ne mesure pas la longueur physique de la voie. Les sources officielles LMU/SimHub pour stands et drapeaux restent à auditer et valider en jeu; pas de changement de la logique de drapeaux.
- Mur pilote (01/12/2026, décidé avec Nathan) : trafic : notre catégorie en carrés avec la position de classe, les autres en petits ronds
  juste au-dessus (voir `pit-wall-foundation.md`). Stands : la mesure LMU (entrée +
  dernier stand + 25 m) est tracée tout de suite en pointillés (« STANDS EST. »), puis en trait plein une fois confirmée par
  les passages ; la voie confirmée est gardée par circuit dans `Documents\Endurance Manager\Stands.json` (route `/pits`,
  `PitMemory.cs`) et relue à la séance suivante. Classement : 10 lignes, les 3 premiers puis 3 devant nous, nous et 3 derrière.
  Devant le nom : logo de la marque (19 marques, sinon texte), puis le badge d'arrêt `T12 · arrêt (jaune) · voie entière (blanc)`
  (`PIT` + les mêmes temps en direct pendant l'arrêt) et la pénalité en rouge. Colonnes Leader et Relatif (écart en course à
  nous, mesuré sur la piste, en tours au-delà d'un tour).
  Badge des stands après le nom.
- Tests navigateur : dimensions, visibilité des lignes, niveaux stables, interpolation circulaire, bornes inconnues/estimées. Fluidité réelle et bornes à valider en session LMU. Aucune modification du flux partagé au site.

## Pit Wall Foundation (01/12/2026)
Pour toute reprise, lire [pit-wall-foundation.md](pit-wall-foundation.md) : référence épinglée, registre des sources, rejeu visuel réel du HTML, critères de validation et étapes restantes. Les données de replay incomplètes ne sont pas complétées artificiellement. Aucun changement de visuel ni de lecture LMU dans ce lot.


### Animation des bretelles (02/12/2026)
- La géométrie confirmée, les limites, le zoom et la mémoire des stands sont inchangés. Le flux local ajoute le septième champ `mPitState` du scoring (déjà utilisé pour le classement), sans modifier les six champs existants. La position et le statut sont lus sur la même horloge de rendu. L'entrée utilise l'état 2 (pas 1, simple demande), la sortie l'état 4 et les transitions inPits observées. La courbe suit la longueur dessinée de chaque bretelle, y compris au bouclage. Sur un tracé non confirmé on conserve le comportement prudent basé sur inPits. Les limites physiques des bretelles restent estimées par pitSlip (50–120 m) : si LMU n'annonce pas l'entrée avant le limiteur, le préavis reste limité au tampon de rendu ; validation en piste nécessaire.
- Autres catégories : ronds de 10 à 20 px, leader de 18 à 26 px, centrage conservé.


## 03/12/2026 — mur pilote unique (0.4.6)
La référence est exclusivement la page embarquée `src/mur/index.html`, dans la fenêtre native, dans le navigateur et sur tablette. Le guide WPF et le secours WebView2 orientent vers Affichages > Mur des stands pilote > Ouvrir le mur. Le navigateur se lance sur demande, pas automatiquement en cas d'échec natif (éviter une fenêtre externe que CockpitFermer ne contrôle pas).
Au démarrage, `Dashes.All` ne distribue plus le mur Dash Studio historique du 18/11. L'ancien modèle exact ou attesté par le registre local `dashes.json` est sauvegardé hors de DashTemplates dans `Dashs-retirés`, puis retiré. Un fichier personnalisé, non identifié, dossier enrichi ou lien est conservé. Un échec de retrait est isolé de l'installation des trois autres dashs. Dash Studio peut nécessiter un rafraîchissement/redémarrage pour oublier une entrée déjà chargée. Les propriétés Mur.* et la génération historique restaient alors pour compatibilité/tests ; retirées en 0.5 (seule la mise à plat de test `tests/Replay/WallFields.cs` reste, et le retrait de l'ancien modèle chez les pilotes). Aucun changement de HTML du mur récent, de télémétrie, de commandes ou de mur équipage.

## 04/12/2026 — commandes individuelles
Affecter un écran au mur dans Mes affichages, puis associer MurLancer / MurFermer dans Contrôles et événements de SimHub. Les boutons d'ouverture utilisent le gestionnaire natif si affecté. Fermer le mur ne coupe ni le module ni le serveur local ni les rotaries. Secours navigateur explicitement séparé : fermeture manuelle, pas de fermeture de processus navigateur. Test réel Windows : lancement/fermeture seuls, cockpit complet, fermeture en piste sans réouverture avant prochaine entrée, tablette et rotaries intacts.

## 04/12/2026 — 0.4.8
Rôle Control Mapper `EM - Mur pilote - Ouvrir/Fermer` créé indépendamment de la Black Box et des profils. Un appui ouvre, le suivant ferme uniquement la fenêtre native (écran affecté et module actif). Si l'écran est absent, annule aussi l'attente de lancement. Les anciennes actions MurLancer/MurFermer restent ; MurBasculer est également disponible dans Contrôles et événements, ne pas associer les deux voies au même bouton. La page navigateur et la tablette restent indépendantes.
L'ancien modèle dans le dossier canonique DashTemplates est aussi reconnu par son ID d'origine et ses métadonnées intégrées, même réenregistré par Dash Studio. Archivage des octets avant retrait ; identités inconnues, copies personnalisées sous une autre identité, dossiers enrichis et liens conservés. Une actualisation de Dash Studio peut être nécessaire. Vérifier sur le vrai SimHub.

## 08/12/2026 — lisibilité et logos (mur pilote)

- **Logos** : la marque vient du **modèle** de chaque voiture (`model`, lu par LMU au même endroit que le nôtre,
  `LiveShare.cs`), jamais du nom d'engagement ni de l'équipe. Cause du logo Porsche sur une Oreca : « Proton Competition »
  (qui engage des Porsche 963 et des Oreca 07) était rangé comme Porsche. Modèle absent ou marque inconnue : rond neutre.
- **Classement** : modèle et catégorie sous le nom du pilote ; damier 🏁 (« Course terminée ») seulement quand LMU
  confirme l'arrivée (`finish` = 1), gardé jusqu'au changement de séance ; rien pour abandon (2) ou disqualification (3).
  Bouton « Détails » du cadre : dernier tour, meilleur tour (course) et moyenne 5 tours.
- **En-tête** : libellé du temps restant (« Temps de course restant »), tours restants pour une course aux tours,
  « 🏁 Course terminée », « Abandon », « Disqualifié », « Temps écoulé » / « Dernier tour » selon LMU.
- **Énergie** : restant, conso moyenne 5 tours (/T), autonomie en tours, puis dernier tour et moyenne relais ; unités
  % (énergie virtuelle) et L (carburant) dans les titres.
- **Commandes** : deux jauges verticales (frein à gauche, accélérateur à droite), volant en barre horizontale.

## 09/12/2026 — audit ergonomique du mur pilote (DEV)

- Disposition 1920 × 1080, cadres, colonnes, relatif et sources conservés. Cartes pilotes séparées par un fond alterné, bande de couleur de catégorie et ligne personnelle cyan. Mouvement réel de classement : translation 400 ms, carte montante au premier plan, flèche 5 s ; pas d'animation au changement de filtre/session, ni en mouvement réduit. Records violets par catégorie sur toutes les voitures connues, vert réservé au pilote suivi pour ses records personnels ; violet prioritaire. Colonnes de détails inchangées.
- Titres compacts (hors relatif, inchangé), hiérarchie stratégie et autonomie, commandes/électronique plus sobres, changements de réglage 2 s sans clignotement. Les valeurs continues et la durée de pit estimée ne déclenchent pas de surbrillance. Pneu du prochain arrêt : grille avant/arrière 2 × 2, libellés de roue masqués visuellement (accessibilité conservée), donnée inconnue représentée par un tiret sans décaler les roues. Chakra Petch pour les libellés, JetBrains Mono pour les chiffres, comme le dash. Aucun changement de calcul, de trafic ou de télémétrie.
