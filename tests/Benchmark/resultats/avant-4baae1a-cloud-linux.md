# Benchmark avant-4baae1a — 2026-11-28 23:09:11Z

Commit `4baae1ad715fd3aa6b69141f13303c41d029b783` · Ubuntu 24.04.5 LTS · .NET 8.0.34 · Intel(R) Xeon(R) Processor @ 2.10GHz (4 cœurs) · 3 répétitions.
Famille : rejeu et synthétique (sans SimHub, sans LMU). Temps CPU du fil de rejeu ; aucun résultat n'est valable pour le PC de référence (5800X3D) sans mesure faite sur lui.

## Rejeu — Le Mans · Peugeot 9x8, 39 tours, sec, deux arrêts (énergie seule)

| Rép. | Lectures | Boucle P50 µs | P95 | P99 | max | CPU 1 cœur % | Alloc/lecture o | GC 0/1/2 | API LMU /h | Recharge /h | Mur msg/h | Mur o/h |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 85342 | 9.45 | 495.7 | 712.77 | 2949.8 | 0.0659 | 46719 | 31/17/2 | 5407 | 3600 | 3600 | 2075862 |
| 2 | 85342 | 9.32 | 491.28 | 608.4 | 35688.6 | 0.0644 | 46719 | 33/19/5 | 5407 | 3600 | 3600 | 2075888 |
| 3 | 85342 | 9.33 | 486.32 | 636.14 | 37427.2 | 0.065 | 46719 | 33/17/5 | 5407 | 3600 | 3600 | 2075888 |

Modules (1re répétition) :

| Module | Appels | Moyenne µs | P99 µs | Max µs |
|---|---|---|---|---|
| mur local (LiveShare.Local + Wall.Local) | 8535 | 332.58 | 573.94 | 2610.6 |
| mur équipage : message (LiveShare) | 8535 | 126.6 | 243.41 | 1370.54 |
| calculs (Computed.Update) | 85342 | 5.81 | 15.74 | 998.74 |
| propriétés télémétrie | 8535 | 19.46 | 53.5 | 408.07 |
| propriétés chiffres de course | 8535 | 17.04 | 44.41 | 897.62 |
| lecture LMU (LmuMemory.Read) | 85342 | 1.46 | 4.48 | 343.21 |
| chiffres de course (Course.Update) | 8535 | 14.34 | 41.45 | 716.98 |
| propriétés mur | 8535 | 9.58 | 31.17 | 294.53 |
| Télémétrie Mémo (Recorder.Feed) | 85342 | 0.79 | 2.01 | 862.6 |
| API LMU : menu des stands | 4267 | 14.68 | 46.23 | 109.02 |
| mur : images voiture (LiveShare.Frame) | 85342 | 0.65 | 1.63 | 116.55 |
| copie mémoire | 85342 | 0.4 | 0.83 | 58.55 |
| mur local : entrées | 76807 | 0.28 | 0.82 | 79.56 |
| API LMU : état du jeu (GameApi.Read) | 8534 | 0.5 | 0.9 | 53.55 |
| API LMU : stand (LmuApi.Read) | 2 | 51.62 | 58.23 | 58.23 |
| Télémétrie Mémo : fin de séance | 1 | 7.31 | 7.31 | 7.31 |

## Rejeu — Paul Ricard · Oreca 07, 29 tours, pluie, un arrêt (4 pneus pluie)

| Rép. | Lectures | Boucle P50 µs | P95 | P99 | max | CPU 1 cœur % | Alloc/lecture o | GC 0/1/2 | API LMU /h | Recharge /h | Mur msg/h | Mur o/h |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 37392 | 7.86 | 475.17 | 603.02 | 2267.9 | 0.0604 | 45746 | 13/5/1 | 1806 | 0 | 3601 | 2061468 |
| 2 | 37392 | 7.78 | 464.9 | 533.81 | 2639.34 | 0.0577 | 45745 | 14/8/1 | 1806 | 0 | 3601 | 2061468 |
| 3 | 37392 | 8.03 | 478.78 | 745.98 | 2717.94 | 0.0637 | 45745 | 13/6/1 | 1806 | 0 | 3601 | 2061468 |

Modules (1re répétition) :

| Module | Appels | Moyenne µs | P99 µs | Max µs |
|---|---|---|---|---|
| mur local (LiveShare.Local + Wall.Local) | 3740 | 316.35 | 527.9 | 2017.65 |
| mur équipage : message (LiveShare) | 3740 | 120.76 | 228.88 | 1677.43 |
| calculs (Computed.Update) | 37392 | 4.57 | 13.8 | 685.92 |
| API LMU : menu des stands | 1870 | 42.77 | 90.56 | 236.6 |
| propriétés télémétrie | 3740 | 18.95 | 48.38 | 98.32 |
| propriétés chiffres de course | 3740 | 16.59 | 45.9 | 1387 |
| lecture LMU (LmuMemory.Read) | 37392 | 1.39 | 4.3 | 80.87 |
| chiffres de course (Course.Update) | 3740 | 12.49 | 37.52 | 131.66 |
| propriétés mur | 3740 | 9.09 | 32.09 | 84.78 |
| Télémétrie Mémo (Recorder.Feed) | 37392 | 0.78 | 2.37 | 138.27 |
| mur : images voiture (LiveShare.Frame) | 37392 | 0.63 | 1.61 | 77.81 |
| copie mémoire | 37392 | 0.43 | 0.84 | 1019.85 |
| mur local : entrées | 33652 | 0.27 | 0.8 | 95.98 |
| API LMU : état du jeu (GameApi.Read) | 3739 | 0.49 | 1 | 47.56 |
| Télémétrie Mémo : fin de séance | 1 | 4.16 | 4.16 | 4.16 |

## Synthétique

```json
{
  "serveur_local": {
    "vue_sequentielle": {
      "n": 300,
      "moyenne_us": 689.78,
      "p50_us": 650.92,
      "p95_us": 918.99,
      "p99_us": 994.52,
      "max_us": 2802.07
    },
    "vue_16_en_parallele": {
      "n": 200,
      "moyenne_us": 196319.41,
      "p50_us": 4514.5,
      "p95_us": 1664738.13,
      "p99_us": 2670375.61,
      "max_us": 2670953.33
    },
    "clients_lents": {
      "connexions": 48,
      "duree_s": 8,
      "requete_normale": {
        "n": 1,
        "moyenne_us": 9212396.23,
        "p50_us": 9212396.23,
        "p95_us": 9212396.23,
        "p99_us": 9212396.23,
        "max_us": 9212396.23
      },
      "requetes_normales_echouees": 0,
      "fils_avant": 34,
      "fils_pendant": 34,
      "encore_ouvertes_apres_8s": 10
    },
    "corps_200ko_reponse": "200"
  },
  "file_envoi_site": {
    "file_vide": {
      "reached": true,
      "requetes": 0,
      "note": "reached=true sans requête = fausse confirmation de connexion"
    },
    "ecriture_seance": {
      "n": 100,
      "moyenne_us": 244.92,
      "p50_us": 119.97,
      "p95_us": 280.26,
      "p99_us": 418.86,
      "max_us": 10498.1
    },
    "envoi_100_seances_ms": 36.7,
    "requetes_envoi": 100
  },
  "journal_diagnostic": {
    "coupe": {
      "n": 100000,
      "moyenne_us": 0.11,
      "p50_us": 0.08,
      "p95_us": 0.15,
      "p99_us": 0.87,
      "max_us": 271.15
    },
    "allume": {
      "n": 100000,
      "moyenne_us": 1.4,
      "p50_us": 1.15,
      "p95_us": 2.38,
      "p99_us": 6.72,
      "max_us": 156.74
    },
    "allocations_par_ligne_octets": 221
  },
  "code_de_liaison": {
    "parse": {
      "n": 20000,
      "moyenne_us": 0.78,
      "p50_us": 0.53,
      "p95_us": 1.52,
      "p99_us": 2.12,
      "max_us": 746.66
    }
  }
}
```
