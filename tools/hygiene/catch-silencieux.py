#!/usr/bin/env python3
"""Compte les `catch { }` muets du plugin (src/**/*.cs). Le nombre ne peut que baisser.

Une erreur qui compte se journalise : `catch (Exception failure) { Report.Error("Lieu", failure); }`
(chaque sorte une fois en entier, puis seulement comptée). Restent muets : nettoyage, Dispose,
presse-papiers, clics d'ouverture, sondes optionnelles. Voir docs/catch-silencieux.md.
"""
import pathlib, re, sys

MAX = 64  # 2026-12-08 : collecte des stands retirée (68 avant, 92 avant la consolidation 0.5).
root = pathlib.Path(__file__).resolve().parents[2]
pattern = re.compile(r"catch\s*\{\s*\}")
found = []
for path in sorted((root / "src").rglob("*.cs")):
    for n, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        found += [f"{path.relative_to(root)}:{n}"] * len(pattern.findall(line))
print(f"catch muets : {len(found)} (plafond {MAX})")
if len(found) > MAX:
    print("Nouveau catch muet : journaliser avec Report.Error, ou baisser ce plafond si c'est un nettoyage.")
    sys.exit(1)
if len(found) < MAX:
    print(f"Le plafond peut descendre à {len(found)}.")
