# Benchmark apres-98fd053-cloud-linux — 2026-11-28 23:46:47Z

Commit `98fd053a1a3a32271f4b7d77b7b5d160d926431f` · Ubuntu 24.04.5 LTS · .NET 8.0.34 · Intel(R) Xeon(R) Processor @ 2.10GHz (4 cœurs) · 3 répétitions.
Famille : rejeu et synthétique (sans SimHub, sans LMU). Temps CPU du fil de rejeu ; aucun résultat n'est valable pour le PC de référence (5800X3D) sans mesure faite sur lui.

## Rejeu — Le Mans · Peugeot 9x8, 39 tours, sec, deux arrêts (énergie seule)

| Rép. | Lectures | Boucle P50 µs | P95 | P99 | max | CPU 1 cœur % | Alloc/lecture o | GC 0/1/2 | API LMU /h | Recharge /h | Mur msg/h | Mur o/h |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 85342 | 8.99 | 476.28 | 614.72 | 27155.7 | 0.0622 | 46614 | 31/16/2 | 1849 | 42 | 3600 | 2075888 |
| 2 | 85342 | 8.99 | 484.54 | 610.17 | 3060.61 | 0.0628 | 46614 | 32/19/3 | 1849 | 42 | 3600 | 2075827 |
| 3 | 85342 | 8.86 | 466.54 | 548.23 | 2875.08 | 0.059 | 46614 | 32/18/3 | 1849 | 42 | 3600 | 2075862 |

Modules (1re répétition) :

| Module | Appels | Moyenne µs | P99 µs | Max µs |
|---|---|---|---|---|
| mur local (LiveShare.Local + Wall.Local) | 8535 | 316.02 | 556.05 | 3888.56 |
| mur équipage : message (LiveShare) | 8535 | 126.71 | 244.86 | 26674.18 |
| calculs (Computed.Update) | 85342 | 5.67 | 16.43 | 991.17 |
| API LMU : menu des stands | 4267 | 42.65 | 83.29 | 1597.26 |
| propriétés télémétrie | 8535 | 18.86 | 47.97 | 846.26 |
| propriétés chiffres de course | 8535 | 16.39 | 43 | 151.63 |
| lecture LMU (LmuMemory.Read) | 85342 | 1.49 | 4.46 | 2102.6 |
| chiffres de course (Course.Update) | 8535 | 13.34 | 41.2 | 177.8 |
| propriétés mur | 8535 | 9.26 | 33.28 | 82.8 |
| Télémétrie Mémo (Recorder.Feed) | 85342 | 0.79 | 2.04 | 1810.15 |
| mur : images voiture (LiveShare.Frame) | 85342 | 0.63 | 1.6 | 68.44 |
| copie mémoire | 85342 | 0.37 | 0.79 | 43.71 |
| mur local : entrées | 76807 | 0.29 | 0.82 | 68.57 |
| API LMU : état du jeu (GameApi.Read) | 8534 | 0.41 | 0.85 | 48.83 |
| API LMU : stand (LmuApi.Read) | 2 | 87.19 | 94.68 | 94.68 |
| Télémétrie Mémo : fin de séance | 1 | 6.97 | 6.97 | 6.97 |

## Rejeu — Paul Ricard · Oreca 07, 29 tours, pluie, un arrêt (4 pneus pluie)

| Rép. | Lectures | Boucle P50 µs | P95 | P99 | max | CPU 1 cœur % | Alloc/lecture o | GC 0/1/2 | API LMU /h | Recharge /h | Mur msg/h | Mur o/h |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 37392 | 7.94 | 484.1 | 609.99 | 3533.75 | 0.0617 | 45755 | 15/7/3 | 1806 | 0 | 3601 | 2061324 |
| 2 | 37392 | 7.88 | 476.69 | 577.79 | 18789.47 | 0.0601 | 45755 | 15/10/2 | 1806 | 0 | 3601 | 2061468 |
| 3 | 37392 | 7.99 | 484.14 | 657.28 | 3561.75 | 0.0618 | 45755 | 13/7/1 | 1806 | 0 | 3601 | 2061468 |

Modules (1re répétition) :

| Module | Appels | Moyenne µs | P99 µs | Max µs |
|---|---|---|---|---|
| mur local (LiveShare.Local + Wall.Local) | 3740 | 320.16 | 571.57 | 2556.37 |
| mur équipage : message (LiveShare) | 3740 | 125.33 | 249.72 | 3070.18 |
| calculs (Computed.Update) | 37392 | 4.75 | 14.21 | 2137.95 |
| API LMU : menu des stands | 1870 | 45.45 | 93.76 | 159.97 |
| propriétés télémétrie | 3740 | 19.2 | 50.66 | 678.09 |
| propriétés chiffres de course | 3740 | 16.98 | 48.67 | 868.03 |
| lecture LMU (LmuMemory.Read) | 37392 | 1.47 | 4.57 | 653.69 |
| chiffres de course (Course.Update) | 3740 | 12.81 | 37.92 | 875.81 |
| propriétés mur | 3740 | 9.4 | 33.02 | 278.14 |
| Télémétrie Mémo (Recorder.Feed) | 37392 | 0.77 | 2.32 | 74.04 |
| mur : images voiture (LiveShare.Frame) | 37392 | 0.64 | 1.6 | 318.71 |
| copie mémoire | 37392 | 0.39 | 0.82 | 87.44 |
| mur local : entrées | 33652 | 0.28 | 0.83 | 115.72 |
| API LMU : état du jeu (GameApi.Read) | 3739 | 0.42 | 0.88 | 48.24 |
| Télémétrie Mémo : fin de séance | 1 | 3.38 | 3.38 | 3.38 |

## Synthétique

```json
{
  "serveur_local": {
    "vue_sequentielle": {
      "n": 300,
      "moyenne_us": 962.25,
      "p50_us": 931.12,
      "p95_us": 1286.43,
      "p99_us": 1610.57,
      "max_us": 3276.71
    },
    "vue_16_en_parallele": {
      "n": 200,
      "moyenne_us": 24333.97,
      "p50_us": 5541.46,
      "p95_us": 107839.8,
      "p99_us": 203905.33,
      "max_us": 254240.4
    },
    "clients_lents": {
      "connexions": 48,
      "duree_s": 8,
      "requete_normale": {
        "n": 5,
        "moyenne_us": 1917.19,
        "p50_us": 1662.3,
        "p95_us": 3483.59,
        "p99_us": 3483.59,
        "max_us": 3483.59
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
      "moyenne_us": 168.42,
      "p50_us": 78.37,
      "p95_us": 116.03,
      "p99_us": 189.04,
      "max_us": 8517.36
    },
    "envoi_100_seances_ms": 32.9,
    "requetes_envoi": 100
  },
  "journal_diagnostic": {
    "coupe": {
      "n": 100000,
      "moyenne_us": 0.08,
      "p50_us": 0.06,
      "p95_us": 0.1,
      "p99_us": 0.44,
      "max_us": 196.22
    },
    "allume": {
      "n": 100000,
      "moyenne_us": 1.29,
      "p50_us": 1.1,
      "p95_us": 1.92,
      "p99_us": 2.43,
      "max_us": 6145.7
    },
    "allocations_par_ligne_octets": 309
  },
  "code_de_liaison": {
    "parse": {
      "n": 20000,
      "moyenne_us": 1.58,
      "p50_us": 1.29,
      "p95_us": 2.4,
      "p99_us": 3.43,
      "max_us": 734.93
    }
  }
}
```
