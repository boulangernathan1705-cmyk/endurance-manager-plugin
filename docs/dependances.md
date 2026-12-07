# Dépendances externes du plugin (06/12/2026, après la consolidation)

Ce qui reste hors du code Endurance Manager. Plus aucune dépendance historique ou fonctionnelle retirée (Lovely, NeoRed,
ancien mur Dash Studio, Race Dash, ancien plugin compagnon) : le contrôle `IndependenceChecks` (rejeu, CI) refuse toute
adresse réseau hors de la liste ci-dessous et le retour des fichiers retirés ; `tools/identite/verifier.py` refuse l'ancien nom.

| Dépendance | Fonction | Indispensable ? | Licence | Impact sur le fonctionnement | Performances | Risques | Alternatives |
| --- | --- | --- | --- | --- | --- | --- | --- |
| SimHub (SDK `SimHub.Plugins`, `GameReaderCommon`) | Hôte du plugin, propriétés, Control Mapper, sorties (clavier, Bridge, vJoy) | Oui | Logiciel propriétaire gratuit de SimHub ; façade de compilation à nous (`reference/`) | Sans SimHub, pas de plugin | Le plugin tourne dans le processus SimHub (lecture 10 Hz, calculs 1 Hz) | Changement d'API à une version de SimHub (contrôle `ApiCheck` en CI) | Aucune pour un plugin SimHub |
| Le Mans Ultimate : mémoire `LMU_Data` | Télémétrie de la voiture et de la séance | Oui | Données du jeu | Sans elle, pas de chiffres en direct | Copie de 324 820 octets par lecture | Structures changées par une mise à jour ; positions vérifiées contre `SharedMemoryInterface.hpp` le 06/12/2026, à revérifier avec `tools/lmu/verifier-offsets.py` (`telemetrie-lmu.md`) | Aucune équivalente |
| Le Mans Ultimate : API locale `localhost:6397` et classement `localhost:6398` | Menu des stands, temps de service, réglages, classement en direct, tracé de la piste | Oui (commandes, stands, mur) | Données du jeu | Sans elle : pas de profils voiture ni d'estimation d'arrêt | Requêtes espacées (1 à 30 s), hors du fil de lecture | Routes non documentées, peuvent changer | Aucune |
| Newtonsoft.Json | JSON (réglages, API, site, migration) | Oui | MIT, fourni par SimHub (jamais livré par nous) | — | Négligeable | Version imposée par SimHub | `System.Text.Json` impossible en net48 sans livrer de DLL |
| WebView2 (celui de SimHub) | Écran du plugin dans SimHub | Non (écran WPF de secours) | Runtime Microsoft | Sans lui : écran simplifié | Rendu de l'écran : mesuré 56 ms par `/etat` en 0.3.0, pas remesuré | Absent ou ancien sur certains PC | Écran WPF (déjà présent) |
| Edge ou Chrome (mode application) | Fenêtre du mur des stands sur le PC | Non (tablette ou autre navigateur) | Navigateurs du PC | Sans eux : mur par l'adresse réseau | Mur jamais mesuré sur PC | Chemin de l'exécutable introuvable | N'importe quel navigateur, tablette |
| Stream Deck + plugin SimHub pour Stream Deck | Profil « Endurance Manager Racing » | Non | Logiciels Elgato et SimHub | Sans eux : boutons du volant seulement | — | Format de profil changé par Elgato | Boutons du volant |
| Site Endurance Manager (`endurance-manager.app`) | Mise à jour, fiche mémo, mur équipage, journaux de test | Non (le plugin marche sans le site) | Le nôtre | Sans lui : pas d'équipe ni de mise à jour automatique | Envois hors piste ou 1 Hz en partage | Panne ou quotas Cloudflare | — |
| Windows (`user32`, `kernel32`, `ntdll`, `iphlpapi`) | Fenêtres, clavier, processus, port du jeu | Oui | Système | — | Négligeable | — | — |

Outils de compilation seulement (jamais livrés) : SDK .NET, `Microsoft.NETFramework.ReferenceAssemblies` (MIT),
Python avec `cairosvg` (LGPL) et `pillow` (HPND) pour le profil Stream Deck, Node et Playwright pour les tests.
