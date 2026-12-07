# Audit rétroviseurs — 0.4.14 DEV (04/12/2026)

Base de test cumulée 0.4.13 (PR #57), conservée intacte ; PR vers main, ne pas fusionner ni publier. Commandes électroniques, stands, Control Mapper et profils validés par le pilote : ne pas les modifier. Caméras : chantier suivant. Benchmark global en 0.5.0.

## Constat
Le Stream Deck envoie un rôle Control Mapper. KeyboardCombo injecte les modificateurs Windows, attend 60 ms, déclenche la commande siège via Bridge/vJoy pendant 120 ms et attend 140 ms avant relâchement (répétition existante inchangée). Le diagnostic indique maintenant la combinaison, la sortie résolue lors de la dernière impulsion, le nombre de modificateurs injectés et d'impulsions acceptées, le relâchement accepté par Windows et la durée totale. Un appui déjà enregistré sans événement de relâchement est signalé, sans changer le comportement de la file. Aucun appel LMU supplémentaire, aucune écriture de configuration et aucun changement du profil Stream Deck. Un succès d'envoi n'est pas une confirmation du mouvement.

Les affectations clavier réelles ne sont pas prouvées par les fixtures disponibles. Ne pas deviner de scan codes à partir des identifiants LMU. La documentation RaceControl confirme Ctrl gauche, Alt gauche, Ctrl+Alt pour les rétros gauche, droit, central (https://news.racecontrol.gg/general-tips/le-mans-ultimate-how-to-change-your-mirror-fov/). Les trois autres combinaisons et les axes horizontaux restent à vérifier en jeu.

## Essai réel minimal (voiture avec trois rétros réglables, à l'arrêt)
1. Dans les réglages LMU, vérifier les quatre touches de siège réellement affectées au clavier. Ne pas modifier les associations Control Mapper. Si aucune touche clavier n'est assignée, noter cela.
2. En vue cockpit, essayer Ctrl + siège haut puis Alt + siège haut au clavier, ensuite Ctrl+Alt + siège haut. Noter le rétro qui réagit. Essayer siège avant/arrière avec les mêmes modificateurs pour noter le sens réel.
3. Refaire les mêmes commandes avec le Stream Deck ; relâcher complètement entre les appuis. Comparer les résultats et le dernier diagnostic rétros dans Commandes / Diagnostic.
4. Si nécessaire, compléter les 24 directions du catalogue, puis appui long et perte de focus. Aucun mouvement de siège involontaire, aucun modificateur laissé enfoncé.
5. Si clavier seul fonctionne mais Bridge/vJoy ne fonctionne pas, envisager une route entièrement clavier à partir d'une association réelle vérifiée en lecture seule. Pas de changement silencieux des affectations, pas de double envoi. Si les deux échouent, examiner la combinaison et la capacité du véhicule. Si le sens clavier et Stream Deck sont identiques mais contraire au libellé, corriger la correspondance ciblée après confirmation.

Tests Replay ajoutés pour le contenu diagnostic, pas de test réel du clavier, du Bridge ou de LMU. CI Windows à vérifier.
