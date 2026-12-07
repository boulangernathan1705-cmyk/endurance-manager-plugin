# Héritage NeoRed : état et choix (consolidation 0.5, étape 4)

Inventaire complet fait avant le retrait, propriété par propriété : `docs/inventaire-neored.md` (archive).

## Ce qui existe

- `Course.cs` calcule une fois par seconde en roulant une vue de course (`Course.View` : énergie, carburant, stratégie,
  menu des stands, pénalités, météo, fiches piste/voiture). **Le calcul sert au plugin lui-même** : black box, mur pilote
  (réglages, estimation d'arrêt, entrée des stands). Il reste quoi qu'on décide ci-dessous.
- Cette vue est **publiée en propriétés SimHub sous deux noms** : le nom NeoRed (`EnduranceManagerPlugin.Energy.VE.Current_%`,
  311 noms dont 56 d'anciennes versions de NeoRed) et le nom Endurance Manager (`EnduranceManagerPlugin.Course.Energie.VE.Restante_Pct`).
  Publiées et calculées quand Overlay relais ou Mur des stands est actif (`CourseOn`).
- `Convertir un dash NeoRed.ps1` (dans le ZIP jusqu'à 0.4.x) remplaçait `LMU_NeoRedPlugin.` par `EnduranceManagerPlugin.` dans un dash
  NeoRed, y compris les noms construits dans une formule (`'LMU_NeoRedPlugin.Tyre.' + roue + '_…'`).

## Constats

- **Aucun écran, dash ou profil de ce dépôt ne lit ces propriétés**, ni sous le nom NeoRed ni sous le nom EM (le dash de la
  black box lit ses propres noms `BlackBox.*`). Seuls des dashs externes de pilotes, convertis par le script, peuvent les lire.
- Les noms NeoRed sont la condition pour qu'un dash converti marche : les formules qui construisent un nom
  (`Tyre.` + roue) ne peuvent pas être réécrites vers les noms EM, qui n'ont pas la même forme.
- Coût : aucun calcul de plus (délégués lus à la demande) ; 622 entrées dans la liste des propriétés de SimHub.
- Le Race Dash est abandonné (30/11) : les pilotes gardent leurs dashs, souvent NeoRed avec le plugin NeoRed installé,
  qui fournit déjà ces noms.

## Conséquences pour un dash externe selon le choix

- Garder : rien ne change.
- Retirer les noms NeoRed seulement : un dash converti cesse d'afficher ces valeurs ; il faut le rebrancher sur le plugin
  NeoRed (remettre `LMU_NeoRedPlugin.`, le script garde un `.neored.bak`) ou sur les noms `Course.*` à la main.
- Retirer toute la publication : idem, et les noms `Course.*` disparaissent aussi ; le calcul interne reste.

## Décision (Nathan, 06/12/2026) : noms NeoRed retirés

Le plugin ne publie plus que les 316 noms `Course.*`. Le catalogue de `Course.cs` est écrit directement avec ces noms :
plus aucune table ni clé NeoRed, plus de doublons (4 anciens noms NeoRed donnaient la même valeur qu'un autre), plus de
calcul sans lecteur (texte du ratio carburant du menu, jamais publié). Valeurs prouvées identiques avant/après : empreintes
des 316 propriétés sur les deux séances rejouées (`tests/Replay/empreintes/`, contrôle `CourseValues`). Le convertisseur `Convertir un dash NeoRed.ps1` n'est plus dans le
ZIP. Un dash converti avant 0.5 : le rebrancher sur le plugin NeoRed (fichiers `.neored.bak` laissés par le
convertisseur) ou sur les noms `Course.*` (correspondance dans `docs/inventaire-neored.md`).
