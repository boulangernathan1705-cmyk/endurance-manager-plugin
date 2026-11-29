# Benchmark alloc — 2026-11-29 00:45:17Z

Commit `b810e8472bb1264972de90c2b49c96aa28aac6c1` · Ubuntu 24.04.5 LTS · .NET 8.0.34 · Intel(R) Xeon(R) Processor @ 2.10GHz (4 cœurs) · 1 répétitions.
Famille : rejeu et synthétique (sans SimHub, sans LMU). Temps CPU du fil de rejeu ; aucun résultat n'est valable pour le PC de référence (5800X3D) sans mesure faite sur lui.

## Rejeu — Le Mans · Peugeot 9x8, 39 tours, sec, deux arrêts (énergie seule)

| Rép. | Lectures | Boucle P50 µs | P95 | P99 | max | CPU 1 cœur % | Alloc/lecture o | GC 0/1/2 | API LMU /h | Recharge /h | Mur msg/h | Mur o/h |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 85342 | 9.13 | 494.1 | 703.3 | 25915.94 | 0.0648 | 46604 | 31/19/2 | 1849 | 42 | 3600 | 2075888 |

Modules (1re répétition) :

| Module | Appels | Moyenne µs | P99 µs | Max µs | Octets alloués / appel |
|---|---|---|---|---|---|
| mur local (LiveShare.Local + Wall.Local) | 8535 | 335.46 | 545 | 25692.61 | 260651.2 |
| mur équipage : message (LiveShare) | 8535 | 128.58 | 240.78 | 2282.91 | 111909.4 |
| calculs (Computed.Update) | 85342 | 5.85 | 16.43 | 912.61 | 3741 |
| API LMU : menu des stands | 4267 | 43.64 | 85.88 | 258.1 | 854.8 |
| propriétés télémétrie | 8535 | 18.38 | 49.68 | 1222.92 | 2526.8 |
| propriétés chiffres de course | 8535 | 16.65 | 45.83 | 129.8 | 1976.3 |
| lecture LMU (LmuMemory.Read) | 85342 | 1.5 | 4.46 | 180.49 | 1224.6 |
| chiffres de course (Course.Update) | 8535 | 14.17 | 42.54 | 1216.08 | 6730.1 |
| propriétés mur | 8535 | 9.46 | 25.02 | 970.07 | 5958.8 |
| Télémétrie Mémo (Recorder.Feed) | 85342 | 0.79 | 2.03 | 138.24 | 553.3 |
| mur : images voiture (LiveShare.Frame) | 85342 | 0.67 | 1.66 | 120.19 | 270.2 |
| copie mémoire | 85342 | 0.39 | 0.8 | 146.99 | 24.6 |
| mur local : entrées | 76807 | 0.27 | 0.78 | 38.51 | 59.2 |
| API LMU : état du jeu (GameApi.Read) | 8534 | 0.54 | 0.98 | 50.03 | 31.9 |
| API LMU : stand (LmuApi.Read) | 2 | 85.23 | 94.62 | 94.62 | 3156 |
| Télémétrie Mémo : fin de séance | 1 | 7.7 | 7.7 | 7.7 | 952 |

## Rejeu — Paul Ricard · Oreca 07, 29 tours, pluie, un arrêt (4 pneus pluie)

| Rép. | Lectures | Boucle P50 µs | P95 | P99 | max | CPU 1 cœur % | Alloc/lecture o | GC 0/1/2 | API LMU /h | Recharge /h | Mur msg/h | Mur o/h |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 37392 | 8.28 | 496.91 | 783.26 | 8493.31 | 0.0668 | 45745 | 15/7/2 | 1806 | 0 | 3601 | 2061321 |

Modules (1re répétition) :

| Module | Appels | Moyenne µs | P99 µs | Max µs | Octets alloués / appel |
|---|---|---|---|---|---|
| mur local (LiveShare.Local + Wall.Local) | 3740 | 347.57 | 627.1 | 2742.48 | 256383.3 |
| mur équipage : message (LiveShare) | 3740 | 136.33 | 275.59 | 8051.24 | 110386.2 |
| calculs (Computed.Update) | 37392 | 5.25 | 16.98 | 2168.53 | 3677.6 |
| API LMU : menu des stands | 1870 | 45.83 | 101.38 | 384.9 | 841.7 |
| propriétés télémétrie | 3740 | 19.46 | 54.1 | 1507.91 | 2513.6 |
| propriétés chiffres de course | 3740 | 17.76 | 48.57 | 621.57 | 1726.8 |
| lecture LMU (LmuMemory.Read) | 37392 | 1.63 | 5.46 | 773.42 | 1200.7 |
| chiffres de course (Course.Update) | 3740 | 13.34 | 40.17 | 84.37 | 5601.1 |
| propriétés mur | 3740 | 9.76 | 33.89 | 510.98 | 5945.6 |
| Télémétrie Mémo (Recorder.Feed) | 37392 | 0.86 | 2.63 | 356.6 | 487.2 |
| mur : images voiture (LiveShare.Frame) | 37392 | 0.7 | 1.82 | 223.59 | 273.9 |
| copie mémoire | 37392 | 0.43 | 0.91 | 96.04 | 28.1 |
| mur local : entrées | 33652 | 0.29 | 0.85 | 100.92 | 63.1 |
| API LMU : état du jeu (GameApi.Read) | 3739 | 0.56 | 1.06 | 48.08 | 19.2 |
| Télémétrie Mémo : fin de séance | 1 | 3.95 | 3.95 | 3.95 | 952 |

## Synthétique

```json
{
  "serveur_local": {
    "vue_sequentielle": {
      "n": 300,
      "octets_alloues_par_appel": 0.0,
      "moyenne_us": 984.54,
      "p50_us": 973.37,
      "p95_us": 1123.82,
      "p99_us": 1343.7,
      "max_us": 2201.91
    },
    "vue_16_en_parallele": {
      "n": 200,
      "octets_alloues_par_appel": 0.0,
      "moyenne_us": 23612.61,
      "p50_us": 4671.98,
      "p95_us": 103336.82,
      "p99_us": 176753.15,
      "max_us": 201383.95
    },
    "clients_lents": {
      "connexions": 48,
      "duree_s": 8,
      "requete_normale": {
        "n": 5,
        "octets_alloues_par_appel": 0.0,
        "moyenne_us": 1913.09,
        "p50_us": 2212.41,
        "p95_us": 2573.31,
        "p99_us": 2573.31,
        "max_us": 2573.31
      },
      "requetes_normales_echouees": 3,
      "fils_avant": 31,
      "fils_pendant": 31,
      "encore_ouvertes_apres_8s": 0
    },
    "corps_200ko_reponse": "413"
  },
  "file_envoi_site": {
    "file_vide": {
      "reached": null,
      "requetes": 0,
      "note": "reached=true sans requête = fausse confirmation de connexion"
    },
    "ecriture_seance": {
      "n": 100,
      "octets_alloues_par_appel": 0.0,
      "moyenne_us": 321.18,
      "p50_us": 77.82,
      "p95_us": 154.08,
      "p99_us": 263.78,
      "max_us": 23629.02
    },
    "envoi_100_seances_ms": 25.9,
    "requetes_envoi": 100
  },
  "journal_diagnostic": {
    "coupe": {
      "n": 100000,
      "octets_alloues_par_appel": 0.0,
      "moyenne_us": 0.08,
      "p50_us": 0.06,
      "p95_us": 0.1,
      "p99_us": 0.47,
      "max_us": 199.74
    },
    "allume": {
      "n": 100000,
      "octets_alloues_par_appel": 0.0,
      "moyenne_us": 1.38,
      "p50_us": 1.13,
      "p95_us": 2.06,
      "p99_us": 5.51,
      "max_us": 5837.89
    },
    "allocations_par_ligne_octets": 309
  },
  "code_de_liaison": {
    "parse": {
      "n": 20000,
      "octets_alloues_par_appel": 0.0,
      "moyenne_us": 2.96,
      "p50_us": 2.22,
      "p95_us": 3.55,
      "p99_us": 4.74,
      "max_us": 8809.76
    }
  }
}
```
