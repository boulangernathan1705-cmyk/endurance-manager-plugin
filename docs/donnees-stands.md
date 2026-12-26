# Données des stands : ce que le plugin a, ce qui manque

Préparation du futur chantier télémétrie, stratégie et stands. Rien n'est collecté de nouveau ici.

## Deux durées à ne pas confondre

- **Temps de service** : la voiture arrêtée dans son box, du premier au dernier travail. Le jeu le donne.
- **Temps total perdu** : entrée de la voie des stands → sortie, comparé au même bout de piste roulé normalement
  (limiteur, longueur de la voie, freinage et relance, service). Le jeu ne le donne pas.

## Ce que le plugin a déjà (données natives LMU, gardées)

| Donnée | Source | Où |
| --- | --- | --- |
| Vitesse de remplissage carburant et énergie, branchement, 2 et 4 pneus, freins, pilote, aileron, réparations, radiateur, pression ; ce qui se fait en même temps (« …Along ») et l'aléa (« …Random ») | API locale du jeu (`ServiceTimes`, `LmuApi.cs`) | `Course.Stands.Estimation.*` |
| Durée de l'arrêt réglé selon le jeu | API locale (`pitStopLength`) | `Course.Stands.DureeHistoriqueOuEstimee_s` |
| Durée de chaque arrêt fait, décomposé | Mémoire `LMU_Data` + enregistreur de séance | `Live.cs`, sessions envoyées au site |
| Entrée et sortie de la voie des stands (tracé) | API `/rest/watch/trackmap` (voie des stands = type 1) | `PitMap.cs` (DEV, voir stands-carte-lmu.md) |
| Limiteur engagé, dans les stands, dans le garage | Mémoire `LMU_Data` | `Live.cs` |

## Ce qui manque (retiré avec Lovely le 06/12/2026)

Les temps de référence drive-through, stop-and-go et arrêt par circuit et catégorie venaient des fiches Lovely
Sim Racing (CC BY-NC-SA 4.0). Ils ne sont plus publiés ; aucune valeur de remplacement inventée.

À produire par Endurance Manager, par **circuit**, **configuration**, **catégorie** :

1. Longueur de la voie des stands : mesurable sur le tracé du jeu (type 1 de `trackmap`), déjà lu.
2. Limitation de vitesse dans les stands : à lire (règles de la séance dans l'API du jeu ou vitesse stable sous limiteur).
3. Temps de traversée sous limiteur : entrée → sortie, mesuré pendant les arrêts réels (horodatage déjà enregistré).
4. Temps perdu par rapport à un tour normal : temps du tour avec arrêt − service − tour de référence du même pilote,
   ou même portion de piste chronométrée sur un tour sans arrêt.
5. Drive-through = traversée sans arrêt ; stop-and-go = traversée + arrêt imposé (10 s, 30 s…) sans service.

Pistes envisagées : agréger les arrêts déjà envoyés au site par les pilotes (médiane par circuit, configuration et
catégorie, nombre de mesures affiché) ; mesures DEV dédiées pour amorcer un circuit. À concevoir dans le chantier
stratégie, maquette d'abord.
