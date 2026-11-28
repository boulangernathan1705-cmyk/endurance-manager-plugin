# Tests manuels 0.3.0 (sur le PC de Nathan)

Ce que la CI ne peut pas prouver : SimHub, LMU, le volant, le Stream Deck, la tablette. Quatre sessions, chacune avec
ce qu'il faut faire, ce qu'on doit voir, la durée, ce qu'il faut garder et quand c'est réussi.

Avant de commencer : ZIP « Test PR #N » de la PR (Releases), `Installer le plugin.cmd`. Garder une copie du dossier
`Documents\Endurance Manager` et des réglages SimHub (`PluginsData\Common\EnduranceManagerPlugin*.json`).

Journaux : plugin `Documents\Endurance Manager\Retours` (module « Aide au développement » allumé), mesures
`Documents\Endurance Manager\Benchmark`, SimHub `Logs\` dans le dossier de SimHub, réglages
`PluginsData\Common\EnduranceManagerPlugin*.json`, files d’envoi `%LOCALAPPDATA%\EnduranceManager\Combos`, profils `%LOCALAPPDATA%\EnduranceManager\profils.json` (+ `.bak`).

À joindre à chaque retour : le texte de « Copier mon diagnostic » (Diagnostic et aide), et pour B et D l'export de la
Mesure avancée (Documents › Endurance Manager › Benchmark).

## Session A — Installation, écran, migration (30 min, LMU fermé puis au menu)

| # | Faire | Attendu |
| --- | --- | --- |
| A1 | Installer la 0.3.0 par-dessus la 0.2.x, ouvrir SimHub | Le plugin se charge, ancien écran pas affiché. Réglages, profils, dashs et associations du Control Mapper intacts |
| A2 | Accueil | Suivi de configuration : chaque module allumé a sa ligne, « x sur n prêts ». Pas d'étapes Stream Deck tant que « J'ai un Stream Deck » n'est pas cliqué |
| A3 | « C'est fait » sur Dashs & Overlays, fermer et rouvrir SimHub | La ligne reste « Affichage placé » avec la date |
| A4 | Connexion au site | « Connecté · pseudo · communauté » en moins d'une minute. Couper le wifi 5 min : « Site injoignable pour l'instant », puis retour à « Connecté » |
| A5 | Ouvrir `EnduranceManagerPlugin…json` dans PluginsData | Plus de `"Code"` en clair, un `"CodeProtege": "dpapi1:…"` |
| A6 | Guide › Refaire le guide › « Plus tard » ; relancer SimHub | Le guide revient au lancement (il n'est pas marqué terminé). « Terminer » le marque terminé |
| A7 | Mur des stands allumé › tablette sur le même wifi › scanner le QR | Le mur s'ouvre. Sans `?k=` dans l'adresse : page « verrouillée ». « Nouvelle clé » : l'ancienne adresse ne marche plus |
| A8 | Mises à jour | Canal Stable. « Revenir à la version précédente » visible (copie de la 0.2.x gardée) — **ne pas cliquer** sauf pour tester le retour, puis réinstaller la 0.3.0 |
| A9 | Fenêtre SimHub étroite (≈ 860 px) puis large | Menu en icônes, aucune barre de défilement horizontale |
| A10 | Commandes volant | Filtres « À configurer » et « Sans bouton associé » avec leurs nombres |

Données : `Copier mon diagnostic`, capture de l'accueil. Réussi si A1 à A10 sont conformes et si rien n'a été perdu.
Si l'écran web ne s'affiche pas : Guide › « Ouvrir l'ancien écran » doit montrer l'écran WPF (secours).

## Session B — Hypercar hybride (45 min, Peugeot 9x8 ou Porsche 963, essai libre)

| # | Faire | Attendu |
| --- | --- | --- |
| B1 | Diagnostic › Mesure avancée › Lancer, puis rouler 20 min avec overlay, mur local et partage | Tableau rempli ; « lecture complète (en piste) » P99 sous 2 ms attendu ; export JSON/CSV |
| B2 | Sortir des stands avec une recharge réglée au garage (ex. 6) | Diagnostic : « Recharge · dernière valeur connue : 6 · lu en sortie des stands à hh:mm:ss ». Stream Deck : la même valeur |
| B3 | Changer la recharge en piste | La valeur affichée ne change pas en piste (LMU ne la donne pas) ; elle se met à jour au prochain passage aux stands |
| B4 | Profils : mémoriser « Sec » (appui 2 s), changer TC/ABS, appuyer 1× puis 2× sur « EM - Profil 1 » | Popup au 1er appui, application au 2e dans les 5 s, page Profils : « Appliqué en entier » et le temps |
| B5 | Pendant une application, rentrer au garage | Application arrêtée, « Non appliqué » ou « Appliqué en partie », jamais « en entier » |
| B6 | Stream Deck : TC, ABS, carto, recharge moteur coupé | Les valeurs absentes affichent « — », jamais 0 |
| B7 | Demande d'arrêt et pénalités sur le Stream Deck | Comme en 0.2.x (aucun changement voulu) |

Données : export Mesure avancée, `Mesurer-SimHub.ps1 -Scenario B-hypercar -Minutes 20` en parallèle, diagnostic. Réussi si B2/B3 sont
conformes, B4/B5 donnent le bon résultat, et aucune valeur inventée en B6.

## Session C — GT3 (30 min, une GT3 sans hybride, sec puis pluie si possible)

| # | Faire | Attendu |
| --- | --- | --- |
| C1 | Rouler 15 min, Stream Deck branché | Recharge « — » (pas d'hybride), aucune lecture de recharge dans le diagnostic |
| C2 | Profils Sec / Pluie, appliquer en piste | Comme B4 ; les réglages absents de la voiture ne sont pas « réussis » (« valeur indisponible ») |
| C3 | Commandes volant › Tester une commande voiture et une caméra | Réponse de FMT comme en 0.2.x |
| C4 | Overlay relais Bandeau et Colonne | Identiques aux aperçus de Dashs & Overlays |

Réussi si C1 à C4 sont conformes.

## Session D — Endurance et stabilité (2 h ou plus, course ou essai long, partage allumé)

| # | Faire | Attendu |
| --- | --- | --- |
| D1 | `Mesurer-SimHub.ps1 -Scenario D-endurance -Minutes 120` + Mesure avancée, un coéquipier regarde le mur du site la moitié du temps | CPU de SimHub stable ; mémoire privée qui ne monte pas de plus de ~20 Mo/h ; poignées et fils stables |
| D2 | Couper le wifi 2 min pendant la course | Partage « Coupé, nouvel essai », puis reprise seule ; séances gardées, envoyées au retour |
| D3 | Deux arrêts aux stands | Recharge relue à chaque sortie (B2) ; mur et overlay justes |
| D4 | Fin de séance | Séance envoyée (Connexion au site › Envois au site : « Dernier envoi ») |

Données : CSV de `Mesurer-SimHub.ps1` (croissance par heure), export Mesure avancée, diagnostic. Réussi si aucune
croissance continue de la mémoire ou des poignées, aucune erreur dans le journal, et D2/D4 conformes.

## Hors sessions (une fois, Nathan)

- Créer la clé de signature (`docs/publier.md`), puis vérifier sur une bêta qu'une mise à jour signée s'installe seule et
  qu'une DLL modifiée à la main est refusée puis remplacée au redémarrage.
