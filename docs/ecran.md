# L'écran du plugin (page web, 22/11/2026)

Maquette validée par Nathan : https://claude.ai/artifact/4Mk7xop6UwQkNpvoPejYte (charte du site : Arial gras, titres
crème, petits titres or, fond à motif circuit, 4 bandes sous le bandeau, boutons cyan en dégradé).

- **La page** : `src/ecran/index.html` (+ `bandeau.jpg`, `tech-pattern.svg`), rangée dans la DLL (EmbeddedResource
  `ecran/…`). Menu à gauche : Accueil ; Pour moi (Overlay relais, Réglages voiture en course, Black box sur boutons, Mur
  des stands) ; Avec mon équipe (Télémétrie Mémo, Mur des stands équipages, Aide au développement) ; Assistance (Guide,
  Signaler un souci, Mises à jour). Sous 900 px de large, le menu passe en icônes.
- **Accueil** : état de SimHub, LMU et du site (barre de couleur à gauche), le partage en 3 interrupteurs avec leur « ? »
  (Mur des stands, Mur des stands équipages, Télémétrie Mémo), la voiture en cours, les 7 modules.
- **Guide** : 4 étapes (Bienvenue, Modules, Site facultatif, C'est prêt), ouvert tout seul tant que `GuideDone` est faux.
- **Données** : `ScreenApi.cs`. `GET /etat` (tout ce que la page montre, JSON) et `POST /action` (`{ do: "…" }`).
  Servies par `WallServer.cs`, **seulement** pour ce PC : connexion locale, en-tête `X-EM: 1` (aucun autre site ne peut
  l'envoyer sans demander) et `Host` localhost. La page sous `/ecran/` n'est servie qu'en local.
- **Le serveur** tourne toujours sur ce PC (pour l'écran) ; il s'ouvre au wifi seulement quand le module Mur des stands
  est allumé (`Start(network)`), sur le même port si possible.
- **Dans SimHub** : `WebScreen.cs` prend le contrôle WebView2 de SimHub par réflexion (`Microsoft.Web.WebView2.Wpf`,
  dossier de données `%LOCALAPPDATA%\EnduranceManager\ecran`). Absent ou en échec : `Shell` remet l'écran WPF
  (`SettingsControl`, `Guide`). La page Guide a aussi un bouton « Ouvrir l'ancien écran ».
- **Black box sur boutons** : pour l'instant, « Régler mes boutons » ouvre l'écran du moteur de commandes dans une fenêtre.
  À refaire dans la page (onglets Préparation / Commandes, voir la maquette).
- **Mise à jour (02/12/2026)** : la vérification reste automatique, mais aucune fenêtre Windows n'est ouverte au lancement de SimHub. Le dialogue de version disponible est intégré à la WebView du plugin, hors piste et hors guide, une fois par version et par lancement après « Plus tard ». Les nouveautés installées restent dans Paramètres › Mises à jour. Le téléchargement, la vérification et le retour arrière restent inchangés. Le processus externe attend la fermeture normale de SimHub (30 s), force uniquement le processus d'origine identifié par PID et date de démarrage si nécessaire, vérifie sa sortie avant de relancer. Trace dans update/redemarrage.log ; test réel Windows nécessaire. Aucun arrêt pendant la conduite n'est autorisé par le bouton de mise à jour.
- **Photos** : `tests/Preview` les fait avec Edge sans fenêtre (`#profils`, `#guide:1`… ouvrent une page).
- **Non vérifié sur un vrai PC** : présence de WebView2 dans le dossier de SimHub, rendu dans l'onglet du plugin.


## Centre cockpit (27/11/2026, étape 1)

- Les identifiants de pages et réglages `relais`, `bb`, `profils`, `mur` restent compatibles avec les anciennes versions et les liens de mise à jour.
- Dashs & Overlays : catalogue des trois affichages actifs, état de présence sur disque, installation via le mécanisme existant et accès au dossier DashTemplates. Le raccourci Dash Studio est tenté par réflexion et indique explicitement si indisponible. Aucune commande de lancement/arrêt de dashboard inventée. Le switch relais ne commande que le moteur de calcul des overlays.
- Commandes & Black box : les commandes, associations lues, tests et préparation LMU restent inchangés ; onglet Stream Deck distinct avec export du profil Racing embarqué, raccourcis vers les profils et le catalogue Dashs & Overlays. Depuis la fiche du dash Black box, « Configurer les boutons » ouvre l’onglet Commandes. Control Mapper demeure la source des associations. Aucun mapping parallèle.
- Le mur personnel et le partage équipe gardent leur moteur et leurs pages, sans modification du rendu.
- Suite après validation et inventaire des API réelles de SimHub : lancement/arrêt/écran des dashs, capture/édition de liaison via Control Mapper (y compris Fn, rotary, conflits), sans modifier les mécanismes de commandes validés ; audit spécifique du mur séparément. Garder le secours WPF fonctionnel ; cette étape modifie seulement la page web et les nouveaux accès de gestion des dashs.


## Parcours pilote novice (28/11/2026)

- Guide orienté objectifs, récapitulatif des étapes plutôt que promesse de disponibilité. Accueil avec prochaines étapes, pages Connexion au site, Stream Deck et Diagnostic. Les confirmations Stream Deck sont manuelles et limitées à la session ; aucun changement des touches, profils exportés, rôles ou moteurs.
- État site : code enregistré distinct de connexion confirmée. Nouvelles installations (fabrique de paramètres) : partage et Mémo désactivés ; les paramètres existants sont relus sans migration forcée. Maintenance des associations repliée par défaut, hors parcours normal.
- Les erreurs d’action restent visibles jusqu’à fermeture ; lecture interrompue signalée, rendu évité si contenu identique. Vérifier en vrai SimHub les transitions, focus, guide et import ; pas d’API native supplémentaire.
- Restent à réaliser/valider : vérification matérielle des commandes, aperçus réels des dashs, QR du mur, historique des synchronisations, parité de l’ancien écran WPF et tests de migration sur installation réelle.

### Navigation des commandes (28/11/2026)

Lecture immédiate à la navigation, une seule requête locale en vol, préchargement ponctuel lorsque le moteur est démarré. Cache en mémoire de la session WebView : un état léger ne l’efface pas ; arrêt moteur l’invalide. Les données précédentes restent visibles, mais les actions sont désactivées pendant la vérification ou en cas d’erreur. Les rôles Control Mapper s'appellent « EM - … » (migration : `docs/identite-em.md`) ; le nom du moteur et ses détails sont réservés au diagnostic. Aucun changement au moteur ni au profil Stream Deck. Mesurer le délai réel dans SimHub.


## Consolidation 0.3.0 (28/11/2026)

- **Suivi de configuration** (Accueil) : `setupTasks()` mêle ce que le plugin voit seul (moteur de commandes, profil
  mémorisé, serveur du mur, connexion vérifiée) et ce que le pilote confirme (« C'est fait »). Les confirmations sont dans
  les réglages du plugin (`Settings.Setup`, `Setup.cs`), plus dans la WebView : « date|contexte ». Le Stream Deck n'a
  d'étapes que si le pilote dit en avoir un ; ses confirmations deviennent « à refaire » si le profil Racing est exporté
  à nouveau (empreinte du fichier). « Repartir de zéro » et « Retirer » effacent la confirmation des boutons.
- **Guide** : « Plus tard » = fermé pour ce lancement de SimHub (`guideLater`, en mémoire) ; « Terminer » = `GuideDone`.
- **Requêtes** : `fetchJson` avec AbortController (`/etat` 4 s, actions 12 s, longues 60 s) ; une lecture partie avant un
  clic est ignorée (`actSeq`) ; une action d'un genre à la fois ; jamais renvoyée seule après un délai.
- **Pages** : Commandes (filtres), Stream Deck (`deck=1` : `DeckCheck`, versions et extension lues sur le PC), Dashs
  (aperçus `src/ecran/dashs/`), Profils (résultat), Mur (adresse locale et réseau, QR dessiné par la page, nouvelle clé),
  Connexion au site et Diagnostic (envois, « Copier mon diagnostic » nettoyé par `Report.Clean`, Mesure avancée
  `perf=1`), Mises à jour (canal, installation manuelle, retour arrière).
- Une action irréversible demande un 2e clic (`armed()`), jamais une boîte de dialogue du navigateur.
- Test : `tests/ecran-navigateur.mjs`. Les confirmations Stream Deck « limitées à la session » (paragraphe du 28/11
  ci-dessus) sont remplacées par ce suivi.


## Refonte de simplicité 0.4.0 (29/11/2026)

> Depuis le 30/12/2026, l'Accueil n'existe plus : le plugin s'ouvre sur Mes affichages, avec « À faire » en haut (`todoBox()`).
> Commandes est une seule page (`commandsPage()`), une ligne par sous-page.

- Navigation principale réduite à cinq destinations : Accueil, Affichages, Commandes, Mon équipe, Paramètres. Les anciennes pages, identifiants et liens restent accessibles comme sous-pages. Pas de changement des actions serveur, moteurs de commandes, télémétrie ou formats site.
- Accueil : état du cockpit, lancement/fermeture des fenêtres natives, état du jeu et du compte, suivi de configuration uniquement s'il reste des étapes. Ne pas prétendre que Dash Studio est piloté par le gestionnaire natif.
- Affichages : liste des affectations existantes ; ajout depuis les outils disponibles ; détails ouverts sur demande, moniteurs et outils annexes repliés. QR tablette, catalogue et secours restent dans la rubrique Affichages. Les fenêtres USB dédiées et anciens dashs restent gérés dans SimHub.
- Commandes : vue d'ensemble, sous-pages volant/Black Box, profils, Stream Deck et rotaries. Rotary : un sélecteur et une position édités à la fois ; les chemins SimHub et widgets sont repliés dans les options avancées. Apprentissage confirmé explicitement et annulation à la sortie. Sauvegarde explicite conservée.
- Mon équipe : liaison et partage facultatifs. Paramètres : modules, mises à jour, assistance ; diagnostic USB et benchmark dans les informations techniques repliées. Les outils d'assistance et de secours ne sont pas supprimés.
- Tests navigateur des anciennes et nouvelles routes, menu à cinq entrées, configuration repliée, capture rotary et placement natif, lancement depuis l'accueil. Validation matérielle et parcours par des pilotes novices restent à réaliser.


## Réactivité de l'écran — benchmark 0.4.2 (02/12/2026)

- L'adresse IP du mur est mémorisée 30 s maximum, invalidée lors d'un changement d'adresse réseau ou du démarrage/arrêt du serveur. Le port et la clé sont toujours lus au moment de construire l'URL : une nouvelle clé est donc immédiate. Aucun changement de l'écoute, de l'authentification ou des flux du mur.
- La lecture des manifestes Stream Deck (cache 15 s) se fait sur le fil de la requête HTTP avant le passage sur le dispatcher. Le cache partagé du moteur est synchronisé. Les lectures Control Mapper et les commandes restent sur leur fil habituel. Le secours WPF du moteur conserve son ancien chemin ; ses mesures ne sont pas couvertes ici.
- Les notes de la version installée sont mémorisées 30 s dans l'écran. Les files d'envoi et sauvegardes restent lues comme avant : leur coût mesuré est faible et leur fraîcheur est importante. Pas de modification du rendu HTML, du moteur LMU ou des fréquences.
- Mesure avancée : `9f commandes EM · profils Stream Deck (hors fil SimHub)` isole le coût du scan, `9b` mesure désormais uniquement le travail restant sur le fil graphique.


## Simplification ergonomique (chantier)

- Titres Chakra Petch (ressource locale du mur), texte Segoe UI, surfaces neutres et boutons plats. Anciens identifiants de pages redirigés vers les pages regroupées.
- Assistance : signalement et diagnostic réunis ; outils de mesure, valeurs brutes, capture et inventaire USB réservés à une bascule développeur de session. Secours conservés.
- Affichages : retrait dans le brouillon, confirmé par Enregistrer ; trois modes manuel / démarrage SimHub / entrée en piste. Réutilise l'état LMU hors garage. Actions CockpitFermer et CockpitLancer conservées ; réarmement après deux secondes hors piste. Le mode piste seul peut maintenir la lecture LMU active. À vérifier dans SimHub réel.

- 02/12/2026 : suppression du choix Stable/Bêta, y compris les anciens réglages et l'action locale. Mise à jour automatique exclusivement depuis endurance-manager.app, même si le compte est relié à dev. Retour arrière conservé. Tests locaux via ZIP de PR ; publication après validation vers le site dev puis main.


### Densité et disposition des affichages (02/12/2026)
Maquette compacte validée : barre d'actions en tête, une liste de lignes (statut, écran, mode et icônes avec titres accessibles), éditeur sous la ligne sur deux colonnes PC, une seule transaction à la fois, confirmation de retrait et sauvegarde/annulation dans l'éditeur. Écrans détectés en pied et aide contextuelle repliée. Suppression du doublon des interrupteurs de modules et de la répétition du logo (image unique). Espacements, champs et cartes réduits globalement ; deux colonnes lorsque la largeur le permet. La configuration, les actions SimHub et le moteur d'affichage restent inchangés. Tests navigateur : édition, retrait/annulation, absence de défilement pour deux affichages à 1280 × 820, capture de l'éditeur. Validation visuelle réelle et densité des autres écrans à poursuivre si nécessaire.


### Pages validées ensemble (02/12/2026)
- Dashs : trois aperçus existants côte à côte, sans filtres ; installation/Dash Studio/dossier, réglage relais dans un bloc. Stream Deck renommé Installer le Stream Deck, états compacts, confirmations existantes repliées si terminées ; correction de détection (processus lancé indépendant du chemin, version SimHub 1.0.0.0 non interprétée). Installation/export réel inchangé.
- Partager : connexion et switches de partage ; Affichages comporte Mur des stands pilote (tablette et secours existants) et Mur des stands équipage (ouverture du mur web du site, pas de nouveau moteur local). Les autres pages déjà validées sont conservées ; Volant & Black Box sera un chantier distinct.

- Rotaries : édition directe des noms, ajout/retrait individuel, quatre maximum ; réglages avancés repliés. Apprentissage groupé par tickets de capture existants, un cran à la fois, refus des entrées en double, abandon sans remplacer les anciennes associations si interruption ; sauvegarde explicite. Le retrait renumérote les slots suivants, le pilote est averti de vérifier les affichages individuels. Validation matérielle GT Neo nécessaire ; premier cran doit générer un événement après armement.

### Vérification des commandes volant (02/12/2026)
Un état LMU inconnu (jeu fermé, REST indisponible, sortie ou Control Mapper non vérifiable) n'est jamais compté comme une commande à préparer. Les associations détectées restent affichées indépendamment. Préparation uniquement explicite, après lecture récente des commandes et contrôle de la sortie ; aucune modification de l'API LMU, du moteur de commandes, de la logique d'affectation ou des associations existantes. L'accueil distingue associations détectées et essai confirmé ; la confirmation manuelle reste disponible sur la page commandes. Le jeu doit être accessible pour vérifier la préparation réelle.

Catalogue des commandes : toutes les fonctions restent accessibles, même décochées. Filtres explicites Toutes, Sélectionnées, Non sélectionnées, Liaison LMU manquante, Sans bouton ; recherche dans toutes les familles. Si une case fait sortir une commande du filtre, retour à Toutes dans sa famille, groupe ouvert. L'action existante bbCheck est conservée. L'aide explique le choix des fonctions, les associations Control Mapper, la préparation LMU, les commandes API et clavier. Aucun changement du moteur de commandes, de l'API ou des associations.

Audit des commandes (02/12/2026) : Mes associations affiche les entrées physiques décrites par Control Mapper avec périphérique et numérotation utilisateur, les rôles réutilisés mémorisés/détectés et les rôles historiques ; un profil Stream Deck détecté ne garantit pas une touche opérationnelle. Catalogue toujours accessible, recherche globale, préparation avancée par défaut limitée aux fonctions associées sélectionnées (choix explicite du catalogue complet). Les secondaires occupées restent intactes ; la préparation ne reçoit que les nouvelles liaisons à créer ou réutiliser. Le reset explicite conserve son chemin de recréation à partir de la lecture LMU post-reset. Test manuel : observation des changements TC/TC2/TCSlip/ABS, carto, ARB par la télémétrie existante, sans nouvelle requête ni confirmation causale. Pas de validation temps réel de la recharge garage. La file API stands conserve son propre résultat. 

Maintenance : préparation/retrait interdits en piste ; nettoyage attend le retour de l’Undo du moteur et relit les liaisons précédemment possédées avant de délier Control Mapper. Sauvegarde commune avant nettoyage/reset ; restauration bloquée si structure, mode ou dossier différents, sans promesse de reconnaissance d'identifiants matériels de sauvegardes anciennes. Préparation par défaut des entrées physiques associées, pas du profil Stream Deck simplement détecté. Conflit de sortie existante laissé intact. Les opérations destructives nécessitent encore un essai dédié sur sauvegarde de test.

03/12/2026 — Commandes : au premier accès, choix conserver (par défaut) ou repartir de zéro, option déjà configuré, report sans validation. Choix local distinct de la confirmation des essais. Le guide général renvoie à Commandes ; le catalogue et les actions manuelles restent accessibles. Préparation et reset explicitement déclenchés, jamais au choix de la méthode. Réinitialisation à double confirmation, sauvegarde puis contrôle de l’effacement LMU avant de toucher Control Mapper. Affichage du résultat, restauration LMU fermé.

### 04/12/2026 — redémarrage 0.4.8
La fermeture de fenêtre peut laisser SimHub dans la zone de notification. L'assistant PowerShell identifie le PID et son heure de création et confirme qu'il détient le handle du processus avant toute demande de fermeture WPF. Signal d'autorisation unique par tentative, arrêt normal attendu 30 s, arrêt forcé ciblé si nécessaire, sortie vérifiée avant relance. En cas d'assistant absent/bloqué, ne pas fermer SimHub ; le journal est créé côté plugin avant son lancement. Aucun changement de préférence de minimisation, aucune API SimHub non vérifiée. Le test Windows lance le vrai script avec un processus de test, pas SimHub. Essai réel requis avec l'option de réduction activée/désactivée ; la transition 0.4.7 vers 0.4.8 utilise encore l'ancien assistant.
- 30/12/2026 : Mon équipe (`teamPage`) et Paramètres (`settingsPage`) en lignes, voir `decisions.md` ; `/etat?team=1` ajoute `driving` (coéquipiers en piste).
