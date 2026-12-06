# Erreurs avalées (`catch { }`)

Une erreur que le plugin dépasse sans rien dire est invisible au diagnostic. Règle :

- **Elle compte** (lecture du jeu, de l'API LMU, envoi au site, mur, moteur de commandes, mise à jour,
  restauration) : `catch (Exception failure) { Report.Error("Lieu", failure); }`.
  `Report.Error` n'écrit rien si le journal d'aide au développement est coupé, écrit chaque sorte
  d'erreur une fois en entier, puis la compte seulement (au plus 200 sortes, le reste sous « autres »).
  Le décompte part dans le journal de session.
- **Elle ne compte pas** : nettoyage d'un fichier temporaire, `Dispose`/`Stop` à la fermeture,
  presse-papiers, clic qui ouvre un dossier ou une page, sonde optionnelle (dossier Steam, version de
  Stream Deck), journal lui-même (`Report.cs`), mesures de banc (`Perf.cs`, `GuidedBenchmark.cs`),
  outil de migration hors SimHub (`Migrator.cs`, il a son propre rapport).

Étape 9 de la consolidation 0.5 : 92 lignes muettes relues, 25 journalisées. La CI
(`tools/hygiene/catch-silencieux.py`) refuse tout nouveau `catch { }` muet : le plafond ne fait que baisser.
