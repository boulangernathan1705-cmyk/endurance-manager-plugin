# Sécurité du plugin 0.3.0

Ce qui protège le pilote, ce qui reste à faire, et comment le vérifier. Les tests cités sont dans
`tests/Replay/Consolidation.cs` (`dotnet run --project tests/Replay -c Release -- controles`).

## 1. Mises à jour signées (P0) — `src/Update.cs`, `src/UpdateTrust.cs`

**Avant (0.2.x)** : le plugin téléchargeait `plugin.json` et la DLL depuis l'origine du code de liaison, sans signature.
Un code de liaison venant d'un autre domaine pouvait donc faire installer n'importe quelle DLL.

**Maintenant** :
- Deux sources seulement, écrites dans le code : `https://endurance-manager.app` (stable) et
  `https://dev.endurance-manager.app` (bêta), dossier `/downloads/simhub/v0/`. Le domaine du code de liaison ne choisit
  plus la source (il choisit seulement le canal par défaut : bêta pour un plugin relié au site de test).
- HTTPS, port par défaut, aucune redirection suivie, taille bornée (manifeste 64 Ko, DLL 20 Mo).
- Manifeste signé `manifeste.json` = `{ payload, signature, cle }`, ECDSA P-256 / SHA-256. Seule la **clé publique** est
  dans le plugin (`UpdateTrust.Production`). Le manifeste dit le produit, le canal, la version, la taille et l'empreinte
  SHA-256 de la DLL.
- Refusé : autre produit, autre canal, signature fausse, clé inconnue, version plus ancienne ou égale (pas de retour en
  arrière par le serveur), DLL dont la taille ou l'empreinte diffère.
- Vérifié avant l'écriture, relu après l'écriture, puis vérifié au redémarrage suivant (`attendu.json`, `Updater.Tidy`) :
  une DLL qui ne correspond pas est **signalée** (page Mises à jour) et la précédente reste gardée dans
  `update\precedente\` ; le retour se fait **à la main** (« Revenir à la version précédente »), jamais tout seul.
- « Revenir à la version précédente » (page Mises à jour) remet cette copie, à la demande du pilote.
- **Sans signature valable** (aujourd'hui : aucune clé de production créée), le plugin annonce la version mais ne
  l'installe pas tout seul : le pilote installe à la main (`Installer le plugin.cmd`). Aucun contournement.

**À faire par Nathan, une fois** (voir `docs/publier.md`) : créer la clé (`tools/signature/Creer-cle.ps1` sur son PC),
mettre la clé privée dans le secret GitHub `UPDATE_SIGNING_KEY`, coller la clé publique dans `UpdateTrust.Production`.
La clé privée n'est jamais dans le dépôt ; `sign.ps1` refuse de signer si la clé publique n'est pas dans le code.

Tests : `UpdateSigned` (signature fausse, autre clé, autre produit, version plus ancienne, DLL modifiée, redirection,
hôte non autorisé, restauration après une DLL abîmée).

## 2. Partage en direct (P0) — `src/LiveShare.cs`

- Le jeton permanent du pilote (code de liaison) n'est envoyé qu'au site lui-même (`LinkCode.TrustedOrigin` :
  `endurance-manager.app` ou un sous-domaine, HTTPS, port par défaut, chemin `/`).
- Le relais (second compte Cloudflare) ne reçoit qu'un **laissez-passer de 5 minutes** limité à la salle de la communauté
  (`/api/combos/plugin/live/pass`). Son adresse est acceptée seulement en `wss`, port par défaut, chemin `/socket`, un seul
  paramètre `pass=`, hôte du relais ou sous-domaine du site (`RelayAllowed`).
- Aucune redirection suivie. Changement de code : connexion fermée tout de suite, rien de ce qui était prêt pour l'ancien
  code n'est envoyé avec le nouveau (`LinkChanged`). Reconnexion avec attente croissante (5 s → 60 s).

Tests : `LinkDomains`.

**Reste (site)** : la salle du relais est par communauté, pas par équipage. Un pilote d'une communauté voit les voitures
des autres équipages de la même communauté. C'est le fonctionnement actuel du site, à décider côté site.

## 3. Code de liaison et vraie connexion (P0/P1) — `src/Sync.cs`, `src/LinkCheck.cs`, `src/LocalSecret.cs`

- Un code d'un autre domaine est refusé dès le collage (« Code refusé »), jamais utilisé.
- Le code est chiffré pour le compte Windows (DPAPI, `CodeProtege` dans les réglages). Les anciens réglages en clair sont
  relus une fois puis réécrits chiffrés. Copiés sur un autre PC : « Code à recoller ».
- « Connecté » seulement après une vraie réponse du site (`GET /api/combos/plugin/status`) : plus de fausse confirmation
  sur une file vide (0.2.x disait « vérifié » sans aucune requête). États : non relié, vérification en cours, connecté,
  injoignable (nouvel essai 1 → 10 min), code retiré (401), accès refusé (403).

Tests : `LinkVerified` (file vide, code refusé, réseau coupé), `LinkDomains`.

**Limite** : revenir à une version 0.2.x après la 0.3.0 perd le code (chiffré) : il faut le recoller.

## 4. Rapports « Aide au développement » (P1) — `src/Report.cs`

- Chaque rapport part avec le code qui était actif quand il a été écrit (dossiers `a envoyer\<liaison>`) ; un autre code
  ne l'envoie jamais. Module coupé : rien n'est envoyé.
- Avant l'écriture, sont masqués : codes `EMCOMBO1`, `pass=`, `Bearer`, empreintes de 64 caractères, nom d'utilisateur
  Windows dans les chemins.
- Refusés par le site : gardés à part avec la raison, visibles dans Connexion au site et Diagnostic. File bornée
  (200 en attente, 30 jours). Suppression possible depuis l'écran (avec confirmation).

Tests : `ReportsIsolated`.

## 5. Serveur local (P1) — `src/WallServer.cs`

- Écran du plugin (`/etat`, `/action`) : ce PC seulement, en-tête `X-EM`, `Host` localhost. Aucune commande depuis le
  réseau.
- Mur sur tablette : seulement si le module est allumé, et avec la **clé** donnée dans l'adresse ou le QR code
  (`?k=…`, puis un cookie `HttpOnly`, `SameSite=Strict`). « Nouvelle clé » invalide les tablettes déjà ouvertes.
- `Host` doit être une adresse IP ou `localhost` (pas de nom de domaine qui pointerait sur le PC), requêtes d'autres
  sites refusées (`Sec-Fetch-Site`), en-têtes `nosniff`, `X-Frame-Options: DENY`, `no-referrer`.
- Limites : 24 connexions, 16 venant du réseau, 6 par adresse ; en-têtes en 3 s, 5 s par connexion ; corps 64 Ko (413) ;
  un fil court par requête (plus de famine du pool).

Mesure (`tests/Benchmark`, synthétique) : 48 clients lents depuis la même adresse ne laissent plus aucune connexion
ouverte après 8 s (10 avant) ; un corps de 200 Ko reçoit 413 (200 avant). Les requêtes normales de **la même adresse**
sont refusées pendant l'attaque (limite par adresse) : un appareil du réseau ne peut pas bloquer l'écran du PC, qui
garde au moins 8 places.

Tests : `LocalServer`.

## 6. Ce qui n'a pas changé (à savoir)

- LMU n'a pas d'authentification sur son API locale (`localhost:6397`) : tout logiciel du PC peut la lire.
- La DLL FMT Companion embarquée reste celle de 0.5 (source perdue) : non auditée ligne à ligne.
- Le relais et le site ne font pas partie de ce dépôt ; leurs protections sont dans `app-endurance-manager`.
