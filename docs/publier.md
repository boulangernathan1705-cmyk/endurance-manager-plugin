# Publier une version

1. Dans la PR : monter `<Version>` dans `src/EnduranceManager.SimHub.csproj` (x.y.z, jamais réutiliser un numéro) et
   écrire `src/changements.json` pour cette version : une phrase par changement, `type` = `nouveau`, `mieux` ou
   `corrige`, `page` = la page de l'écran où ça se trouve (`home`, `relais`, `profils`, `bb`, `mur`, `memo`, `equipe`,
   `dev`, `guide`, `souci`, `maj`) ou rien. La CI refuse un numéro différent du csproj. Le pilote les lit dans la petite
   fenêtre de mise à jour (`UpdateWindow.cs`) avant et après la mise à jour.
2. Nathan fusionne la PR dans `main`. La CI publie la Release `vx.y.z` avec `plugin-endurance-manager-x.y.z.zip`
   (DLL, `Installer le plugin.cmd`, `Convertir un dash NeoRed.ps1`, `plugin.json`) et `plugin.json` à part (version,
   taille, empreinte SHA-256, changements).
   Si aucune exécution « push » n'apparaît dans Actions après la fusion (fusion faite par une appli), lancer
   Actions › Plugin › Run workflow sur `main` : la Release part de la même façon.
3. La même exécution de la CI ouvre la PR du site (`app-endurance-manager`, branche `plugin-x.y.z` vers `dev`) qui
   remplace `connectors/simhub-plugin/v0/` par la DLL, le `plugin.json` et l'installeur de la Release. Il faut une fois
   pour toutes le secret `SITE_TOKEN` dans ce dépôt (Settings › Secrets and variables › Actions) : un jeton GitHub
   « fine-grained » limité au dépôt du site, avec Contents et Pull requests en écriture. Sans lui, la CI avertit et
   rien ne part : faire alors cette PR à la main avec les mêmes fichiers.
4. Fusionner la PR du site dans `dev` (CI verte), puis elle part en production avec la release du site, après le
   « go prod » de Nathan. Alors seulement les plugins installés la proposent dans SimHub. Le site sert `v0/` deux fois
   (`scripts/build.mjs`) : `/downloads/simhub/v0/` pour les 0.x et la page Télémétrie Mémo, `/downloads/simhub/` (même
   DLL annoncée 2.99.0) pour que les anciens 2.x passent une fois à la 0.x. Le build du site refuse un `plugin.json`
   qui ne correspond pas à la DLL.

Le zip de la Release s'installe aussi tout seul : son installeur prend la DLL posée à côté de lui.

Chaque version affiche son identité « x.y.z (commit) » dans l'onglet Général.

## Clé de signature des mises à jour (facultative)

Choix de Nathan (01/12/2026) : on fait confiance au site. Sans clé, depuis la 0.4.1, le plugin installe seul la
version annoncée par `plugin.json` du site (https, sans redirection), si la DLL a exactement la taille et l'empreinte
SHA-256 annoncées. Les plugins 0.3.0 à 0.4.0 s'installent une dernière fois à la main.

Pour ajouter plus tard une signature (un site piraté ne pourrait plus servir de DLL piégée) :

1. Sur le PC de Nathan, PowerShell : `tools\signature\Creer-cle.ps1`. La clé privée part dans le presse-papiers (une
   sauvegarde chiffrée pour ce compte Windows est faite dans `Documents\Endurance Manager\Signature`) et la clé
   publique s'écrit dans `cle-publique.txt`.
2. GitHub › ce dépôt › Settings › Secrets and variables › Actions › New secret `UPDATE_SIGNING_KEY` : coller.
3. Coller la ligne de `cle-publique.txt` dans `UpdateTrust.Production` (`src/UpdateTrust.cs`), PR, fusion.
4. Dès lors, chaque Release sur `main` joint `manifeste.json` signé, et la PR du site le range dans
   `connectors/simhub-plugin/v0/` (le build du site vérifie qu'il annonce bien la DLL).

Clé perdue : `tools\signature\Recuperer-cle.ps1` (même compte Windows). Clé compromise : nouvelle clé, nouvel
identifiant (`kid`) dans `UpdateTrust.Production`, l'ancien retiré ; les plugins déjà installés suivent à la version
suivante installée à la main.

## PUBLIC et DEV (décision du 03/12/2026, mise en œuvre 04/12)
Un dépôt, une source, une identité de DLL et un pipeline. La compilation par défaut PUBLIC exclut PitCapture, PitReferenceCatalog, PitFingerprint et GuidedBenchmark ; la variante -p:EmEdition=DEV les inclut. Deux ZIP, même version/commit, installation alternative (jamais deux DLL dans SimHub), associations et réglages communs. La CI construit et contrôle les deux, le ZIP DEV est joint aux préversions de PR et aux artifacts, jamais à la PR du site ni au manifeste stable. DEV désactive la recherche, l'installation et le retour des mises à jour PUBLIC : le nouveau ZIP DEV est installé manuellement en attendant un canal DEV dédié. Le pilote conserve Assistance et diagnostic simple, sans benchmark/collecte. Les changements expérimentaux restent en PR, aucune fusion ou mise en production sans validation.

04/12/2026 — Livraison PUBLIC uniquement : compilation PUBLIC explicite, vérification du marqueur BuildEdition.Name dans la DLL et du SHA-256 avant la création du manifeste et la copie vers le site. plugin.json annonce edition PUBLIC. Les notes destinées aux pilotes excluent collecte/calibration et benchmark DEV ; le ZIP DEV reste dans les préversions et artifacts GitHub. Aucun déploiement de préversion sur le site stable.
