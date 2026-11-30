# Télémétrie hybride — SimHub 9.13.9 / LMU

Base : mur pilote V6, 0.4.0. Aucun changement de design, API LMU, commandes ou contrat réseau.

| Donnée | Source de production | Décision |
|---|---|---|
| Menu des stands, estimation du service, garage, prévisions, pneumatiques | API REST / WebSocket LMU | conserver intégralement |
| Température pneus affichée | méthode Black Box validée en jeu | conserver |
| VE, consommation, position, réglages, drapeaux | LMU_Data / calculs EM | conserver; zéro VE connu = valide |
| Charge batterie | LMU_Data, secours SimHub ERSBatteryPercent | comparer et valider sur 3 lectures différentes, tolérance 2 points, âge <= 500 ms, même séance et véhicule |
| Batterie API currentBattery / maxBattery | API LMU | conserver, ne pas mélanger unités |
| Écarts adversaires / microsecteurs | calculs EM et LMU | comparaison diagnostic uniquement : nouvelles fonctions NCalc/JS, accès C# et sémantique non validés |
| Stream Deck / Control Mapper | intégration SimHub actuelle + commandes EM | conserver les profils; migration des formats uniquement après test matériel |

SimHub 9.13.9 introduit ERSBatteryStored, ERSBatteryMax, ERSBatteryPercent et améliore les microsecteurs (option globale non activée par défaut). Source : https://www.simhubdash.com/download-2/ . Pas de repli sur ERSPercent, ni de dépendance Lovely. Les anciennes versions restent compatibles (propriété absente = pas de secours).

## Validation
- Replay : batterie native 0/100, source de secours après accord, rejet des valeurs périmées, changement de véhicule, VE à zéro.
- En jeu : comparer les trois propriétés SimHub et LMU sur LMH/LMDh, essayer véhicule non hybride et changement de séance; vérifier le diagnostic et la propriété Voiture.Hybride.Source.
- Microsecteurs : comparer avec l'option SimHub activée/désactivée, identités des adversaires, tours de retard, pit et passage de ligne; ne pas basculer le moteur avant preuve.
- Stream Deck : tester import et états natifs avec version 9.13.9/Stream Deck 7.6; conserver profil et commandes existants.
