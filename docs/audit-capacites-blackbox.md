# Références Black Box — 04/12/2026
Huit références du pilote : LMH, LMDh, Hypercar non hybride, LMP2 WEC, LMP2 ELMS, LMP3, GTE, GT3. Ordre :
- HY : TC, TC Cut, TC Slip, ARB AV/AR, bias, migration (libellé identique au bias), cartographie ; recharge seulement hybride (MotorState > 0).
- LMP2 WEC/ELMS : TC, TC Cut, bias, cartographie.
- LMP3 : TC, TC Cut, bias.
- GTE : TC, TC Cut, TC Slip, bias, cartographie.
- GT3 : TC, TC Cut, TC Slip, bias, ABS, cartographie.
Les plages mémoire restent un contrôle de disponibilité. Classe inconnue : heuristique précédente. Les libellés de crans spécifiques (E-P1/A-P1, 6 Balanced, autres cartographies) exigent des tables par modèle confirmées ; pas de correspondance inventée. Cartographie thermique : convention 0/1 existante, Race GT3 et Course ailleurs selon les captures. Profils filtrent les réglages non disponibles ; données sauvegardées et commandes globales conservées. Mur local utilise déjà Settings ; télémétrie brute et contrat site inchangés. Stream Deck générique inchangé.
Arrêt aux stands : projection seulement. Dents à zéro et aucune pièce détachée, sans indication de suspension endommagée, masquent DAMAGE ; une indication positive conserve la ligne. DRIVER affiché si plus d'un choix conducteur exploitable dans le menu, inconnu conservé. STOP/GO et PENALTY masqués lorsque compteur scoring nul, pas de distinction de type garantie. Inconnus conservés sauf estimation dents intactes sans mesure suspension ; valider en piste dégâts invisibles et course swap. Payload, Step, Send et FMT inchangés. Tests synthétiques des huit références et transitions ajoutés. Pas de nouvelle requête LMU.
