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
  qu'une DLL modifiée à la main est signalée au redémarrage (page Mises à jour : « La DLL chargée n'est pas celle attendue ») ; le retour à la version précédente se fait à la main, avec le bouton.

## Benchmark comparatif (29/11/2026) : d'où vient une lenteur ?

But : savoir si un ralentissement vient d'Endurance Manager, de SimHub, de WebView2 ou de la concurrence avec LMU.
Rien n'est optimisé avant ces mesures. Version : la bêta « Test PR #30 » la plus récente.

### Le plus simple : « Lancer le benchmark.cmd »

Dans le zip de test, dossier `Benchmark` : double-cliquer sur « Lancer le benchmark.cmd », accepter la demande
administrateur (pour PresentMon), choisir la lettre. Le script dit la configuration à mettre, attend Entrée, fait les
2 min de chauffe, lance en même temps la Mesure avancée, `Mesurer-SimHub.ps1` et PresentMon (proposé au téléchargement
s'il manque), arrête et exporte à la fin, puis analyse les FPS. « Z » met tout dans un zip sur le Bureau. Mêmes mesures
que la procédure ci-dessous, sans rien changer aux réglages.

### Avant chaque scénario

- **Mêmes conditions** : mêmes modules, overlays, dashs, Stream Deck, partage, voiture, circuit, réglages graphiques,
  fréquences d'écran et mode d'affichage de LMU. On ne change que la place ou la visibilité de SimHub.
- **Chauffe** : 2 min en piste avant de lancer quoi que ce soit.
- **Trois outils en même temps**, lancés après la chauffe et arrêtés ensemble :
  1. Diagnostic › Mesure avancée : écrire le scénario (« A », « B »…) puis « Lancer la mesure ». À la fin :
     « Arrêter », puis « Exporter JSON » et « Exporter CSV ».
  2. PowerShell : `.\Mesurer-SimHub.ps1 -Scenario B -Minutes 10 -Chauffe 0` (dossier `tests\Benchmark\pc` du ZIP ou du
     dépôt).
  3. PresentMon (administrateur) : `PresentMon.exe --process_name "Le Mans Ultimate.exe" --output_file
     "%USERPROFILE%\Documents\Endurance Manager\Benchmark\fps-B.csv" --timed 600 --terminate_after_timed`, puis
     `.\Analyser-FPS.ps1 ...\fps-B.csv`.
- Tout va dans `Documents\Endurance Manager\Benchmark` : m'envoyer les fichiers du scénario.

### Partie 1 : place de l'interface

| Test | Configuration | Durée |
| --- | --- | --- |
| A | LMU fermé, écran Endurance Manager visible | 5 min |
| B | LMU en piste, Endurance Manager visible sur l'écran secondaire | 10 min |
| C | LMU en piste, SimHub visible sur une autre page (pas Endurance Manager) | 10 min |
| D | LMU en piste, fenêtre de SimHub réduite | 10 min |
| E | LMU en piste, Endurance Manager visible sur l'écran principal si possible | 10 min |

E est **exploratoire** : LMU perd souvent le focus ou change de rendu ; ses résultats restent à part.

À relever (la Mesure avancée et les deux scripts le font) : CPU SimHub, CPU WebView2, mémoire, GC, FPS, temps
d'image, fréquence de lecture, requêtes `/etat`, temps de `/etat`, attente du fil de SimHub (`9a`), temps de calcul
du plugin. En C et D, **zéro requête `/etat` est normal** (l'écran n'est pas affiché ou la page est masquée) : ce
n'est pas une latence nulle. La Mesure avancée dit si l'écran continue de lire fenêtre réduite (« /etat demandés
fenêtre SimHub réduite »).

### Partie 2 : coût du plugin

| Test | Configuration | Durée |
| --- | --- | --- |
| F | SimHub sans Endurance Manager (renommer `EnduranceManager.SimHub.dll` en `.dll.off` dans le dossier de SimHub, SimHub fermé ; le remettre après) | 15 min |
| G | Endurance Manager installé, tous les modules coupés | 15 min |
| H | Utilisation normale du plugin | 30 min |
| I | Tous les modules utiles allumés, endurance | 2 h minimum |

En F, seul `Mesurer-SimHub.ps1` et PresentMon tournent (pas de plugin, pas de Mesure avancée). Mêmes autres plugins
SimHub dans les quatre tests. Tes réglages ne bougent pas : renommer la DLL ne touche pas aux réglages du plugin.

### Comment lire

- Écart B − C ou B − D : coût de l'écran affiché (plugin + WebView2 + SimHub).
- Écart G − F : coût du plugin chargé sans module ; H − F : en usage normal.
- `/etat` lent avec `9a` (attente du fil de SimHub) élevé et `9b`/`9d` faibles : SimHub occupé, pas le plugin.
- `/etat` lent avec `8e`/`8g`/`8n` (disque) élevé : lecture disque à optimiser.
- `11 page · de la reconstruction à l'image suivante` élevé : rendu WebView2.
- Retards de lecture (> 200 ms) ou fréquence < 9,5 Hz en piste : à regarder avec le CPU et les FPS du même moment.
