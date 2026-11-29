# Cockpit 0.4.0 — décisions du 29/11/2026

Chantier expérimental séparé de la stabilisation 0.3.0. Branche issue de la PR #30 consolidée (6f4b1c6), sur demande du pilote. Ne jamais intégrer la 0.4.0 dans la 0.3.0 ; après livraison de cette dernière, retarget vers main et vérifier les derniers correctifs. Ne pas fusionner, monter la version livrée ni publier sans validation.

## Rotary (validé)

- De zéro à quatre sélecteurs indépendants, un seul configuré par défaut chez le pilote qui en a quatre physiquement. Ne pas supposer que quatre sont installés.
- Nombre de positions configurable (premier moteur : 2 à 12, 12 pour le GT Neo). Noms libres définis par le pilote, sans obligation de les associer à une donnée du jeu.
- Afficheur indépendant : nom de la fonction, non le numéro physique. Permanent ou temporaire ; emplacement par sélecteur ou regroupement à proposer. Mode dash seul facultatif.
- Surbrillance d'un widget uniquement si la position lui est explicitement associée. Une fonction externe (volume, essuie-glaces...) doit fonctionner sans widget ni donnée télémétrique.
- Lecture seule du matériel et des associations existantes ; ne pas créer de sortie virtuelle ni envoyer de commande LMU pour afficher un nom. Ne pas modifier les rôles Control Mapper existants.
- Détecter l'état réel au lancement et après reconnexion ; si absent, ambigu ou non vérifiable, état inconnu, pas de valeur mémorisée présentée comme vraie.

### Première tranche technique

`src/RotaryManager.cs` est un modèle indépendant de SimHub et du rendu : quatre slots, définitions copiées, instantanés physiques injectés, mode d'affichage, nom et identifiant de widget facultatif. Aucun polling, aucune commande ni dépendance SimHub. `tests/Replay/RotaryChecks.cs` teste les quatre slots, les états inconnus, les noms et l'expiration des fenêtres. Le modèle n'est pas encore branché au plugin ; pas de fonctionnalité matérielle ni écran utilisable dans cette tranche.

### Deuxième tranche : lecture et configuration (expérimentale)

- `RotaryInputs.cs` lit uniquement les propriétés existantes `InputStatus.JoystickPlugin.*` via `PluginManager.GetPropertyValue` (signature déjà présente dans reference/simhub-api.txt). Les propriétés joystick sont notamment documentées par les utilisateurs de SimHub : https://github.com/SHWotever/SimHub/issues/2302 et https://github.com/bibimax-org/simhub-encoder. Ne pas recopier de code externe.
- Au plus 20 échantillons/s ; zéro lecture des entrées si aucun rotary configuré. Toutes les entrées d'un rotary doivent être renseignées et lisibles ; exactement une active. Manquant, invalide ou ambigu : inconnu. Aucun appel API LMU, aucune écriture Control Mapper. À valider : disponibilité et fraîcheur des propriétés à l'arrêt du jeu et après débranchement (SimHub peut conserver des valeurs ; ne pas promettre de détecter une déconnexion si la source ne l'indique pas).
- Page Rotary Manager : 0 à 4 sélecteurs, 2 à 12 positions, noms libres, modes, durée et widget optionnel ; saisie manuelle du chemin de propriété ou apprentissage assisté expérimental. Configuration dans GeneralSettings, sans requête externe. Les chemins dupliqués sont refusés. L'état actif est visible dans le diagnostic de la page. Les propriétés `Rotary.1.Name/Label/Position/Widget/Known/Visible` (jusqu'à 4) sont exposées à SimHub ; Visible est une intention d'affichage, pas une fenêtre existante.
- Tests Replay : aucune lecture désactivé, échantillon initial, cadence, ambiguïté, propriété manquante, config invalide. Pas de validation réelle des entrées GT Neo.
- À faire : vérification d'identité et de présence matérielle, fenêtres sans focus et leur placement, regroupement, tests matériels et benchmark. Ne pas supposer que les événements InputPressed suffisent pour connaître la position initiale. Les changements UI/Plugin ont été reportés sur la PR 30 sans remplacer les mécanismes de sécurité/ergonomie de la 0.3.0.

## Gestion des affichages (validé)

- Une page Endurance Manager dédiée à nos seuls outils : choisir l'écran, identifier, lancer/fermer individuellement et simultanément, mémoriser l'affectation et le lancement automatique.
- SimHub Devices reste responsable du matériel et de sa configuration ; pas de duplication du menu Devices.
- Écrans Windows : fenêtre native sans barre ni bordure, plein écran sur le moniteur choisi, pas de prise du focus, restauration après déconnexion, gestion DPI. Premier essai : mur personnel existant. Conserver le mode actuel en secours.
- USB dédiés : étudier en priorité le moteur USB de SimHub (VoCore/USBD480). Vérifier les API réellement exposées et le cycle de vie ; ne pas inventer une méthode ni ouvrir le périphérique en parallèle. Si l'injection de notre rendu est impossible, étudier un conteneur Dash Studio compatible, sans nouveau pilote USB.
- Le Wi-Fi et le partage site restent optionnels. Aucun trafic Cloudflare pour le cockpit local.

## Race Dash (validé pour l'orientation, maquette à valider)

Référence ergonomique : NeoSuperDash 1.6.1.3. Conserver les jauges inspirées de LMU, les cadres qui délimitent les groupes, la densité, les repères et les différents états ; identité Endurance Manager. Ne pas copier les ressources ou le code d'un autre produit sans autorisation. Inventorier les dépendances et les formules avant de proposer la maquette. Ne pas lancer une refonte graphique générique. Inventaire du ZIP : [race-dash-inventaire-neosuperdash.md](race-dash-inventaire-neosuperdash.md).

## Validation

CI Replay/ApiCheck, puis essais Windows avec SimHub et LMU : plusieurs écrans, USB, focus, DPIs, reconnection, coût CPU/GPU/frametimes (120 et 240 Hz), aucune modification des commandes ou du contrat site. Aucun résultat matériel n'est revendiqué avant essai.

### Troisième tranche : apprentissage et réutilisation

- Lecteur commun `JoystickInput.cs` : normalise seulement les noms d'entrées physiques, lit des valeurs booléennes/0/1 et retourne inconnu autrement. Réutilisable pour diagnostics de boutons, Fn et futurs assistants ; ne remplace pas FMT, les profils ni la télémétrie.
- Capture explicitement déclenchée, durée 15 s, écoute passive de `InputPressed` via la même signature que BlackBoxRoles. Le nom reçu doit correspondre à une propriété joystick et sa valeur doit être observée active avant confirmation manuelle. Aucune association écrite automatiquement ; pas de sortie virtuelle. Saisie manuelle en secours. Format des événements physiques à vérifier sur SimHub réel.
- Propriétés dynamiques : SimHub peut renvoyer null avant le premier appui (https://github.com/SHWotever/SimHub/issues/637, https://github.com/SHWotever/SimHub/issues/2302). Premier tour complet du sélecteur éventuellement nécessaire. Déconnexion et état initial non garantis par cette API ; un état vieux de plus de 500 ms sans DataUpdate est invalidé.
- Mesure avancée : point `Rotary · lecture des entrées SimHub` ; tests de capture et navigateur ajoutés. Le plein écran et les fenêtres restent des travaux distincts.

### Quatrième tranche : fenêtres natives et gestionnaire d'écrans

- `DisplayPlan.cs` valide les affectations et calcule les coordonnées physiques, y compris les écrans à gauche/au-dessus du principal et les petites résolutions. Regroupement ou fenêtres séparées, pas les deux. `Displays/DisplayManager.cs` gère le cycle de vie sur le dispatcher WPF. Moniteurs Windows uniquement, identifiant DeviceName (peut changer après réorganisation Windows, vérifier l'affectation avant usage). Fenêtre topmost sans barre ni bordure, ShowActivated=false, style Win32 NOACTIVATE/TRANSPARENT, placement SetWindowPos sur les bounds complets (pas WorkArea). Rendu WebView2 existant pour le mur ; ancienne ouverture navigateur conservée. Les fenêtres natives sont pour le moment en lecture seule, clics traversants ; interaction mur possible via ancien mode. DPI, focus, écrans USB Windows, reconnexion et fermeture à valider sur PC réel.
- Page Gestionnaire d'écrans : sélection et identification des moniteurs, affectation/coins, sauvegarde, auto au démarrage SimHub, lancement et fermeture individuels et globaux. Actions CockpitLancer/CockpitFermer mappables dans SimHub. Seuls le mur et les rotaries sont réellement disponibles pour ce backend ; les autres dashs restent dans Dash Studio. Rotary : affiche le nom choisi, permanent ou temporaire, sans numéro obligatoire, un par fenêtre ou groupés. Mode Dashboard uniquement ne crée pas de fenêtre. Timer arrêté si aucun affichage demandé, 100 ms avec rotary, 500 ms mur seul, énumération écrans toutes les 2 s en fonctionnement. Point de mesure avancée Cockpit · fenêtres natives.
- Tests Replay de géométrie/configuration et tests navigateur du gestionnaire ; aucune preuve de rendu physique tant que le pilote n'a pas testé.

### USB dédiés : étude, pas d'API inventée

- https://github.com/SHWotever/SimHub/wiki/Dashstudio---USB-Displays : le moteur USB SimHub sélectionne un dashboard dans Devices. https://manual.simhubdash.com/device-definition-authoring/supported-screens : MMF exporte le rendu SimHub vers un consommateur, pas une entrée de frames arbitraires.
- https://github.com/v-33diaz/Encoders-SimHub-Plugin : exemple externe d'injection d'un overlay DOM dans un navigateur CefSharp VoCore, pas une API officielle stable de sélection/rendu complet. SDK https://github.com/SHWotever/SimHub/wiki/Plugin-and-extensions-SDKs : interfaces internes non garanties. Ne pas copier ce code ni appeler une méthode privée non vérifiée. Prochain essai : inventaire en lecture seule des signatures de la vraie installation SimHub, puis adaptateur isolé/versionné ou conteneur Dash Studio si aucune API fiable. Ne jamais accéder au matériel USB en parallèle de SimHub.

- Diagnostic USB local ajouté : bouton « Copier le diagnostic USB SimHub » hors piste. Inventaire borné des métadonnées des assemblies déjà chargées, sans charger de DLL, lire d'instances, invoquer des méthodes ni enregistrer/transmettre le résultat. Il permettra de choisir les signatures réelles à tester, mais ne constitue pas encore un adaptateur USB.

### Cinquième tranche : finalisation du placement

- Le placement des fenêtres rotary est libre ou par coin. X/Y de 0 à 100 % sur la course disponible du moniteur (pas le bureau global), taille 50–200 % ; limitation à la résolution réelle. Les anciens réglages de coin restent compatibles. Aperçu natif de 5 s, hors piste, sans enregistrer ni activer les commandes ; l’aperçu est fermé par « Tout fermer » ou une nouvelle identification. Le placement est réglé par curseurs, non par glisser-déposer.
- Sécurité de cycle de vie : une erreur WebView2 tardive d'une ancienne fenêtre ne ferme plus une nouvelle instance ; configuration rotary invalide neutralisée au chargement. Aucun changement Control Mapper.
- USB : seul le diagnostic local est prêt ; le moteur d'export USB n'est pas implémenté faute de signature vérifiée sur installation réelle. Dash Studio reste le chemin supporté pour les anciens dashs/overlays et USB dédié. Ne pas confondre écrans USB reconnus comme moniteurs Windows et périphériques VoCore/USBD480.
