# Essai : mise à jour automatique depuis la 0.4.7 PUBLIC (distinct de l'installeur)

## Ce qu'on peut tester, et ce qu'on ne peut pas sans publier

La 0.4.7 PUBLIC ne cherche ses mises à jour que sur le site de production (`https://endurance-manager.app`, adresse
fixée dans sa DLL, `UpdateTrust.StableSite`). La faire se mettre à jour **toute seule** demande donc que la production
annonce la nouvelle version, c'est-à-dire la publier à tous les pilotes : exclu avant validation.

Ce qui change avec cette version n'est pas le remplacement de la DLL par la 0.4.7 (déjà vérifié en vrai depuis la 0.4.1),
mais **ce qui se passe après** : la nouvelle DLL démarre sur une configuration 0.4.7 sans installeur ni migration,
en mode transitoire, puis migre seule à la fermeture de SimHub. Cet état se reproduit exactement en posant la DLL
PUBLIC à la place de l'ancienne, comme le fait le programme de mise à jour de la 0.4.7 (DLL remplacée, rien d'autre).

## Partie A : avant validation (PC de test ou PC de Nathan, sauvegarde faite)

Préparer : une 0.4.7 PUBLIC installée et utilisée (rôles aux anciens noms dans Control Mapper, profil Stream Deck importé,
au moins un profil voiture). Copier le dossier `SimHub\PluginsData` et `%APPDATA%\Elgato\StreamDeck` à part.

1. Fermer SimHub. Prendre `EnduranceManager.SimHub.dll` du **ZIP PUBLIC** de « Test PR #60 » (pas le DEV : le DEV ne
   fait pas de mise à jour et n'est pas l'édition des pilotes). La copier par-dessus
   `C:\Program Files (x86)\SimHub\EnduranceManager.SimHub.dll`. Ne pas lancer l'installeur.
2. Lancer SimHub. Attendu : le plugin démarre ; Black box sur boutons dit « Anciens noms » ; les boutons du volant, la
   black box, un profil voiture et le Stream Deck marchent **avec les anciens noms**. Aucune migration pendant que
   SimHub tourne.
3. Rouler 5 minutes dans LMU : mur, black box, commandes, menu des stands.
4. Quitter SimHub. Attendu : une fenêtre réduite migre ; Stream Deck se ferme puis revient si ses pages changent ;
   message « Migration vers les noms Endurance Manager faite et vérifiée ». En cas d'échec : `auto-arret.txt` écrit,
   rien relancé, aucun nouvel essai automatique.
5. Relancer SimHub. Attendu : rôles « EM - … » dans Control Mapper, **mêmes boutons** ; Black box : « Configuration
   Endurance Manager » ; Stream Deck : touches et valeurs OK ; profil voiture OK.
6. Relancer et quitter SimHub une seconde fois : rien ne remigre.
7. Relever : `%LOCALAPPDATA%\EnduranceManager\Migration\<date>\journal.json` (« terminée »),
   `PluginsData\Common\EnduranceManager.Identity.json`, le diagnostic copié depuis l'écran du plugin.

Variante à faire aussi : quitter SimHub **pendant** l'étape 4 avec Stream Deck ouvert et refusant de se fermer. Attendu :
« migration à la prochaine fermeture », rien de cassé.

## Partie B : à la publication (vraie mise à jour automatique)

Seulement après validation de la partie A et accord de publier. Premier jour : observer un PC en 0.4.7 PUBLIC recevoir
la fenêtre de mise à jour, accepter, vérifier le redémarrage puis les étapes 2 à 7 ci-dessus. Garder la possibilité de
retirer la version du site (remettre l'ancien `plugin.json`) si un problème apparaît.
