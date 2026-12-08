# Identité Endurance Manager (chantier 0.5) : noms, migration, compatibilité

Le plugin et tout ce qu'il crée s'appellent **Endurance Manager** / **EM**. L'ancien nom du moteur de commandes (le
compagnon « FMT companion » intégré en novembre 2026) ne reste que là où il faut le lire pour migrer, listé dans
`tools/identite/exceptions.txt` avec la raison et la condition de retrait. Le contrôle `tools/identite/verifier.py`
(CI, job « écran ») échoue à toute nouvelle mention.

Ce que le contrôle lit :

- le dépôt : noms et contenus des fichiers suivis, textes d'interface compris (écran, mur, XAML, C#) ;
- les DLL compilées (`--dll`) : produit et société « Endurance Manager » exigés, aucune métadonnée à l'ancien nom,
  y compris le moteur de commandes embarqué dans la DLL du plugin ;
- les archives (`--archive`) : ZIP PUBLIC et DEV, profil Stream Deck généré ; noms des entrées, textes, archives et
  DLL imbriquées (exceptions `zip:…`).

Une exception nomme le texte exact admis ; le fichier entier n'est admis que pour l'historique, les tiers, le contrôle
et les dossiers `Legacy/` et `Migration/`. Crédits et licences (`docs/credits.md`, `LICENSE`, lignes « Copyright »,
« licence », « CC BY ») ne sont jamais des anomalies. `--auto-test` vérifie le contrôle lui-même sur une archive piégée.

## Avant → après

| Élément | Avant (≤ 0.4.14) | Après |
| --- | --- | --- |
| Code du moteur | `src/fmt/FmtCompanion/`, projet `FmtCompanion.csproj`, namespace `FmtCompanion` | `src/commands/`, `EnduranceManager.Commands.csproj`, namespace `EnduranceManager.Commands` |
| DLL du moteur | `FMTCompanion.dll`, ressource `fmt/FMTCompanion.dll` | `EnduranceManager.Commands.dll`, ressource `commands/EnduranceManager.Commands.dll` |
| Classe SimHub du moteur | `FMTCompanionPlugin` | `EnduranceManagerCommandsPlugin` |
| Propriétés, actions, NCalc | `[FMTCompanionPlugin.Pit.VE.Percent]` | `[EnduranceManagerCommandsPlugin.Pit.VE.Percent]` |
| Réglages du moteur | `PluginsData\Common\FMTCompanionPlugin.Settings.json` | `PluginsData\Common\EnduranceManagerCommandsPlugin.Settings.json` |
| Rôles Control Mapper | `FMT - Voiture - Phares`, `FMT - Stand - …`, `FMT - Commandes - Suspendre/Activer` | `EM - Voiture - Phares`, `EM - Stand - …`, `EM - Commandes - Suspendre/Activer` |
| Hôte | `Companion.cs`, `CompanionPage.cs`, réglage `Companion` | `CommandEngine.cs`, `CommandsPage.cs`, réglage `Commands` (l'ancien est lu une fois) |
| Classes du moteur | `FmtFunction`, `CompanionControl`, `Commands` | `CommandFunction`, `CommandsControl`, `PitCommands` |
| Profil Stream Deck | `Endurance Manager FMT.streamDeckProfile` | `Endurance Manager Racing.streamDeckProfile` (même identifiant de profil : le réimporter remplace l'ancien) |
| Dossiers | `Documents\FMT companion` | `Documents\Endurance Manager` (sauvegardes : `Sauvegardes commandes`) |
| Mur pilote | marque « FMT » | « EM » |
| Version du moteur | 0.6.0 | 0.7.0 |

Inchangés (déjà EM) : `EnduranceManagerPlugin.*`, rôles « EM - Profil 1/2/3 », « EM - Black box - … »,
« EM - Mur pilote - … ». Les noms tiers (SimHub, `ControlMapperPlugin`, `DataCorePlugin`, LMU, Elgato,
`com.wotever.simhubdynamicbutton`) ne sont jamais renommés.

## Nomenclature des rôles

`EM - <Famille> - <Libellé>`, familles : Voiture, Stand, Caméra, Poste, Commandes. La carte (`src/commands/Migration/RoleMap.cs`)
est **exacte** : chaque rôle du catalogue (et les anciens rôles du stand) a un seul ancien nom et un seul nouveau, seul le
préfixe change. On ne renomme jamais « tout ce qui commence par FMT » : un rôle du pilote qui commence pareil reste tel quel
(il est signalé dans le rapport). 274 rôles, un pour un, vérifiés par `tests/Replay/MigrationChecks.cs`.

## La migration (une seule, `src/commands/Migration/`)

Code C# du moteur, lancé hors de SimHub (SimHub garde le Control Mapper en mémoire et le réécrirait) par :
- l'installeur (`Installer le plugin.cmd`), SimHub fermé, avant de copier la nouvelle DLL ;
- le bouton « Migrer vers EM » de l'écran du plugin (`migrer.ps1` : attend la fermeture de SimHub, migre, relance).
- **automatiquement à la fermeture de SimHub** (choix de Nathan du 06/12/2026, `CommandEngine.MigrateOnClose` appelé par
  `Plugin.End`) tant que la configuration n'est pas migrée : fenêtre réduite, SimHub n'est pas relancé, rien n'est demandé.
  Si SimHub revient (redémarrage d'une mise à jour) ou si Stream Deck ne se ferme pas, rien n'est fait : nouvel essai à la
  prochaine fermeture. Un échec écrit `%LOCALAPPDATA%\EnduranceManager\migration\auto-arret.txt` et arrête les essais
  automatiques jusqu'au bouton.

Étapes (`Migrator.Apply`) :
1. **Détecter** l'état (`IdentityState`) : Neuf, Migré, Ancien (PUBLIC 0.4.7), Mélangé (DEV 0.4.9/0.4.10), Interrompu.
2. **Inventorier** : Control Mapper, réglages du moteur, autres JSON de `PluginsData`, dashs (`DashTemplates/*.djson`),
   pages Stream Deck (`%APPDATA%\Elgato\StreamDeck\ProfilesV2/V3`). Dossiers de sauvegarde et journaux ignorés.
3. **Sauvegarder** chaque fichier touché, à l'octet, avec son empreinte, dans `%LOCALAPPDATA%\EnduranceManager\Migration\<date>`.
4. **Conflits** : deux boutons de sortie qui deviendraient le même rôle, ou les deux fichiers de réglages présents → bloqué
   avant toute écriture (code 1).
5. **Plan** : pour chaque fichier, le contenu final calculé en mémoire (JSON strict, indentation et BOM gardés).
6. **Contrôle préalable** (0.4.17, `FileWriter.cs`) : chaque fichier à changer ouvert en écriture (partagé), ses
   attributs lus, le droit de le supprimer (nécessaire à `File.Replace`) et de créer un fichier à côté testés ; l'ancien
   fichier de réglages doit pouvoir être supprimé, les dossiers des nouveaux fichiers écrits. Un refus (droits, fichier
   tenu par un autre programme, nommé par le Restart Manager de Windows) bloque avant toute écriture (code 1), raison
   dite au pilote ; `status` l'écrit aussi (`ECRITURE=0/1 DROITS=0/1`) pour que l'installeur demande les droits.
7. **Appliquer** : journal « en cours » d'abord, puis pour chaque fichier : copie complète à côté puis `File.Replace`
   avec un nom de côté (l'original reste en place ou revient, quels que soient les codes 1175/1176/1177 de Windows) ;
   refus passagers (antivirus, indexation) réessayés 6 fois sur ~5 s, chaque fois après avoir revérifié que SimHub et
   Stream Deck sont fermés et que le fichier est toujours celui sauvegardé ; si le remplacement reste refusé mais que le
   fichier peut être ouvert seul (aucun autre programme), il est écrit sur place par ce handle exclusif puis relu. Un
   original n'est jamais supprimé pour contourner un remplacement refusé. Lecture seule : levée le temps de l'écriture,
   puis remise et vérifiée (gardée aussi par la restauration).
8. **Vérifier** : empreintes, mêmes boutons et mêmes numéros dans le Control Mapper (seul le nom du rôle change), même
   liste de rôles, plus aucun ancien rôle, réglages du moteur complets (préparations, réutilisations, raccourcis).
9. **Valider les associations** : le numéro de bouton de sortie (celui que LMU écoute) ne change jamais.
10. **Succès enregistré en dernier** : le repère `EnduranceManager.Identity.json` n'est écrit qu'après la vérification.
11. **Restaurer en cas d'échec** : tout fichier remis à l'octet, repère retiré, journal « annulée » (code 2 ; code 3 si
    la restauration elle-même échoue). Le rapport (`rapport.json`, `dernier-rapport.json`) dit alors précisément : fichier,
    opération, exception, HRESULT et code Windows, attributs, chaque tentative, processus SimHub/Stream Deck (PID, session),
    programmes qui tiennent le fichier, résultat de la restauration ; plus un journal technique horodaté (`Trace`).

Noms descriptifs des touches Stream Deck (0.4.17) : le champ `Name` d'une touche faite par le plugin SimHub de Stream
Deck colle ce que fait la touche (« <rôle><libellé> », « <libellé>FMTCompanionPlugin.Deck.X »). Ce n'est pas une
référence, mais il est renommé aussi : seulement les anciens rôles que cette touche déclenche elle-même dans ses réglages
(du plus long au plus court) et l'espace de noms du moteur ; un rôle personnel ou un rôle que la touche ne déclenche pas
reste tel quel et est signalé. Config réelle du deuxième pilote (08/12) : 134 noms, plus aucun ancien nom ensuite.

Propriétés : une installation neuve ne migre rien (repère seul). Une configuration migrée ne remigre pas (deuxième
passage : aucune écriture). Une migration interrompue (coupure) est d'abord restaurée puis refaite. Un saut direct
depuis une vieille version marche (seul l'état des fichiers compte, pas la version d'où l'on vient).

### Codes de sortie et relances

| Code | Sens | SimHub / Stream Deck relancés |
| --- | --- | --- |
| 0 | Fait, ou rien à faire | Oui |
| 1 | Bloquée avant toute modification (conflit, SimHub ouvert, autre opération en cours) | Oui (rien n'a changé) |
| 2 | Annulée après écriture : tout remis et relu à l'octet | Oui (état d'avant vérifié) |
| 3 | Restauration incomplète : journal « en cours » gardé, moteur en attente | **Non** : procédure de remise (`recover`) |
| 4 | État incertain (SimHub démarré pendant les écritures, erreur inattendue) | **Non** : procédure de remise (`recover`) |

Une seule opération à la fois (fichier `verrou` tenu ouvert dans le dossier des sauvegardes). Un retour arrière est
transactionnel comme la migration : les fichiers juste avant le retour sont copiés (`avant-retour-*`, avec empreintes) et
remis si le retour échoue ou est coupé. Il ne prend qu'une migration « terminée » (la plus récente par défaut), est
refusé si un fichier a changé, a été supprimé, ou si un ancien fichier est revenu depuis (sauf `force`), et remet le
repère d'identité tel qu'il était avant la migration.

### Installeur

Une seule opération journalisée, défaite si elle est coupée :

1. Un installeur à la fois (`Installation\verrou`) ; un second s'arrête sans rien toucher.
1b. **Fermeture de SimHub puis de Stream Deck** (0.4.17) : chaque processus listé (PID, session), fermeture polie
   (15 s), arrêt forcé de chaque PID avec la réponse de Windows notée, attente bornée (10 s), puis 4 s pour voir s'il se
   relance tout seul. Résultats : fermé ; **droits** (Windows refuse d'ici : SimHub tourne en administrateur) → toute
   l'installation repart dans une fenêtre administrateur ; **autre session Windows**, **relancé tout seul** ou **bloqué**
   → au plus deux demandes au pilote, puis arrêt propre « rien n'a été modifié » avec le détail. Jamais de boucle.
1c. **Droits administrateur** : demandés une fois, pour toute l'installation (dossier de SimHub non inscriptible,
   `DROITS=0` du contrôle préalable, ou SimHub plus élevé que l'installeur). La fenêtre administrateur reçoit le contexte
   du compte qui a lancé l'installeur (`Installation\eleve-<date>\contexte.json` : ses dossiers LOCALAPPDATA et APPDATA,
   le dossier SimHub, l'empreinte de la DLL) : jamais le profil de l'administrateur, même si un autre compte a donné les
   droits. La migration reçoit toujours `deck=` et `backup-root=` explicites. La fenêtre d'origine affiche ce qu'a fait la
   fenêtre administrateur et relance SimHub et Stream Deck **avec les droits du pilote** (lancé en administrateur
   directement : relance par l'explorateur Windows). Les droits Windows ne sont jamais modifiés.
2. Une installation coupée avant (journal `Installation\en-cours.json` présent) : gardée si tout est en place et vérifié
   (DLL attendue, ancien moteur mis de côté, noms migrés), sinon défaite (étape 7) avant toute autre chose.
3. **Avant tout changement** : DLL en place copiée et vérifiée (`Installation\<date>`), journal écrit (empreintes, place
   prévue pour l'ancien moteur autonome, sauvegardes de migration déjà présentes). Échec (disque plein, droits) : rien
   n'a changé, Stream Deck revient.
4. Migration des noms (codes 0 à 4). 1 ou 2 : rien de changé ou tout remis et vérifié, journal retiré. 3 ou 4 : rien
   n'est relancé, journal gardé pour la reprise.
5. DLL écrite à côté, vérifiée (SHA-256), échangée d'un coup (`File.Replace`) ; ancien moteur autonome déplacé à la
   place notée dans le journal, son empreinte vérifiée.
6. Tout vérifié : journal retiré, Stream Deck et SimHub relancés.
7. **Défaire** : DLL d'avant et ancien moteur remis et vérifiés (droits administrateur demandés si besoin ; refusés :
   rien n'est fait et rien n'est déclaré remis), migration interrompue terminée (`recover`), puis la migration faite par
   **cette** installation annulée (`rollback` sur la sauvegarde apparue après le journal) et vérifiée. Le journal ne part
   qu'une fois tout vérifié ; coupé pendant le retour, l'installeur suivant le refait. Rien n'est relancé tant que ce
   n'est pas fini.

Journal : chaque écriture s'arrête à la moindre erreur (disque plein, accès refusé) et le journal est relu et comparé
avant toute migration ; sinon rien n'est lancé. Retour vérifié : même état des noms qu'avant l'installation (noté dans le
journal) et même fichier Control Mapper à l'octet ; une réponse absente, un état inconnu, Mixed ou différent, ou deux
sauvegardes possibles gardent le journal. La sauvegarde de migration de l'opération est notée dans le journal.

Tests (CI Windows PowerShell 5.1, `EM_TEST_COUPURE`, `EM_TEST_ETAT`, `EM_TEST_ELEVATION`, `EM_TEST_REFUS`) : deux
processus SimHub sans fenêtre, SimHub qui se relance tout seul, arrêt refusé puis fenêtre administrateur (contexte du
compte gardé), Stream Deck ouvert avec une page à migrer, Control Mapper verrouillé, Control Mapper en lecture seule,
installation complète en fenêtre administrateur puis deuxième passage, DLL verrouillée, coupure avant la migration,
après la migration, pendant le retour, juste après la nouvelle DLL, après la copie (gardée), DLL abîmée après la copie
(ancien moteur remis), deux installeurs en même temps, journal impossible à écrire, état absent ou inconnu, vrai état
Mixed, deux sauvegardes possibles. Mise à jour automatique depuis la 0.4.7 : `essai-maj-auto-0.4.7.md`.

La mise à jour depuis le plugin (`Update.cs`) suit la même règle : DLL écrite à côté et vérifiée, mise en place par
renommage (jamais de fichier à moitié copié), relue après coup, ancienne DLL remise et relue en cas d'écart.

### Retour arrière

Bouton « Revenir aux anciens noms » (écran du plugin) ou `lancer.ps1 rollback` : remet les fichiers de la dernière
migration (les fichiers actuels sont d'abord copiés dans `avant-retour-<date>`). Refusé si un fichier a changé depuis la
migration (sauf `force`), pour ne jamais perdre un réglage fait après. Permet de revenir à une 0.4.x.

## Compatibilité transitoire (`src/commands/Legacy/`)

La mise à jour automatique remplace la DLL dans SimHub sans passer par l'installeur. Un pilote PUBLIC 0.4.7 qui reçoit
cette version arrive donc avec ses anciens noms :
- état **Ancien** : le moteur tourne avec les anciens noms (classe d'attente `Legacy/FMTCompanionPlugin`), tout marche
  comme avant ; l'écran affiche « Migrer vers EM », et la migration se fait toute seule à la prochaine fermeture de SimHub. L'export du profil Stream Deck est refusé tant que ce n'est pas migré.
- état **Mélangé** ou **Interrompu** : le moteur attend la migration (aucun appui envoyé avec des noms incertains).
- état **Neuf** : repère écrit, noms EM.

## Fin du mode Legacy

L'absence de rapports pendant un temps ne prouve rien (le site ne reçoit pas l'état d'identité des pilotes, et un pilote
peut revenir après des mois). Le retrait se fait donc sur des conditions vérifiables, en deux temps.

**Conditions, toutes notées sur l'issue #59 :**
1. Migration « Validée en conditions réelles » par Nathan (protocole ci-dessous), sur sa configuration réelle.
2. Chaque pilote connu qui a le plugin a migré : l'écran du plugin affiche « Configuration Endurance Manager » (ou la
   page Diagnostic `identite=Migrated`). La liste des pilotes et leur état est tenue sur l'issue #59.
3. Décision de Nathan sur l'issue, avec la version visée.

**Temps 1 (une version publique) :** `IdentityState.LegacyModeShipped = false`. Un pilote resté sur les anciens noms (retour
après une longue absence, mise à jour automatique depuis 0.4.7) n'est plus servi sous les anciens noms : commandes en
pause avec la raison à l'écran, migration toute seule à la fermeture de SimHub, ou tout de suite avec le bouton, ou par
l'installeur. Rien n'est perdu : c'est la même migration, vérifiée et réversible. Couvert par les tests
(`MigrationChecks`, « sans mode transitoire »).

**Temps 2 (version suivante, si aucun pilote n'a signalé de souci) :** supprimer `src/commands/Legacy/FMTCompanionPlugin.cs`,
les appels `LegacyOwner`, `Identity.Legacy`, le réglage `Companion` de `Plugin.cs`, puis les exceptions correspondantes.

**Ce qui reste tant que l'installeur accepte une ancienne configuration :** `LegacyNames.cs`, la migration (`Migration/`),
`src/Legacy/LegacyFiles.cs` et la ligne de l'installeur qui met de côté une ancienne DLL. C'est le chemin des pilotes qui
reviennent après une longue absence.

## Ce qui reste de l'ancien nom (exceptions justifiées)

Voir `tools/identite/exceptions.txt` : compatibilité transitoire, migration, ancienne DLL mise de côté par l'installeur,
ancienne clé de réglage, docs datées et maquettes (historique, non réécrit), copies de composants tiers. Nom de l'équipe
de Nathan : n'apparaît plus dans le code ni les écrans. Site : seule dépendance, la copie de l'installeur servie par le
site (`connectors/simhub-plugin/v0/installer.cmd`), mise à jour par la PR « plugin-x.y.z » que la Release ouvre.

## Limites connues

- Les noms SimHub supposés (préfixe des propriétés = nom de la classe, fichier `PluginsData\Common\<Classe>.Settings.json`)
  sont ceux observés pour l'ancien moteur ; à confirmer dans le vrai SimHub (protocole ci-dessous).
- Dashs et overlays d'autres auteurs : seules les références exactes au moteur sont réécrites ; un JSON illisible est laissé.
- Stream Deck doit être fermé si une de ses pages change (l'outil le ferme, ou demande de le quitter).
- Incident du 08/12/2026 (deuxième pilote, 0.4.16) : `File.Replace` a répondu 1175 « Impossible de supprimer le fichier à
  remplacer ». Le rapport d'alors ne disait pas quel fichier ni quel programme ; la cause exacte (antivirus, autre
  programme qui tenait le fichier, droits sur un fichier créé par un SimHub administrateur) n'est donc pas prouvée. La
  0.4.17 traite ces trois cas et, si cela recommence, son rapport le dira. L'élévation réelle (fenêtre UAC) et un vrai
  antivirus ne se testent pas dans la CI : seulement chez un pilote.

## Essais manuels dans SimHub (avant toute validation)

1. **PC en PUBLIC 0.4.7** (anciens noms) : installer le ZIP de test avec l'installeur. Attendu : « Vérification des noms »,
   migration faite, SimHub relancé ; Control Mapper : rôles « EM - … », mêmes boutons du volant ; LMU : une commande
   (phares, TC +) marche du premier coup ; Stream Deck : touches de stand et valeurs en direct (VE, pneus) OK.
2. **Mise à jour par le plugin** (sans installeur) sur un PC en 0.4.7 : après le redémarrage de la mise à jour, la page
   Black box sur boutons dit « Anciens noms » et tout marche (la migration ne doit PAS se lancer pendant ce redémarrage).
   Quitter SimHub : une fenêtre réduite migre, Stream Deck se ferme et revient si besoin. Relancer SimHub : noms EM.
3. **PC DEV 0.4.9/0.4.10** (mélange) : moteur « en attente de migration », puis « Migrer vers EM » ; vérifier les rôles
   en double disparus et les boutons gardés.
4. **Deuxième lancement** : rien ne remigre (écran, ligne « Noms des commandes » : « Configuration Endurance Manager. »).
5. **Retour arrière** : « Revenir aux anciens noms », réinstaller la 0.4.7 : tout remarche comme avant.
6. **Installation neuve** (sans configuration) : aucun message de migration, rôles « EM - … » créés directement.
7. Noter dans le rapport : `PluginsData\Common\EnduranceManagerCommandsPlugin.Settings.json` existe, les propriétés
   `EnduranceManagerCommandsPlugin.*` apparaissent dans SimHub (Propriétés disponibles), le journal
   `%LOCALAPPDATA%\EnduranceManager\Migration\<date>\journal.json` dit « terminée ».
