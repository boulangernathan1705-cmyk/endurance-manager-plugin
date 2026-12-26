#!/usr/bin/env python3
"""Compte les couleurs écrites en dur dans le plugin (src/) absentes de tools/charte/palette.txt (base commune avec
le site + palettes du plugin, voir docs/direction-artistique.md).

Le nombre ne peut que baisser, comme les catch muets. Lues : #rrggbb, et #aarrggbb (Dash Studio, WPF) dont seule la
couleur compte, l'opacité est libre (une teinte d'état à 17 % reste dans la charte). Une couleur entièrement transparente
(#00……) est ignorée. Pour une nouvelle couleur : en prendre une de palette.txt, ou l'ajouter d'abord à
docs/direction-artistique.md (et au site si elle est commune) puis à palette.txt. Voir .claude/skills/em-dash/SKILL.md.
Usage : couleurs-hors-charte.py [--liste]
"""
import pathlib, re, sys

MAX = 546  # Branche DEV groupée (#74, #76) seulement : ses écarts datent d'avant la règle. 407 sur main, à y garder.
root = pathlib.Path(__file__).resolve().parents[2]
palette = set()
for line in (root / "tools/charte/palette.txt").read_text(encoding="utf-8").splitlines():
    parts = line.split()
    if parts and not parts[0].startswith("#"):
        palette.add(parts[-1].lower())

hexa = re.compile(r"#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{3})(?![0-9A-Za-z_])")
found = []
for path in sorted((root / "src").rglob("*")):
    if path.suffix not in (".cs", ".css", ".html", ".js", ".xaml") or "bin" in path.parts or "obj" in path.parts:
        continue
    for n, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        for m in hexa.finditer(line):
            value = m.group(0)[1:].lower()
            if len(value) == 3:
                value = "".join(c * 2 for c in value)
            if len(value) == 8:
                if value[:2] == "00":
                    continue
                value = value[2:]
            if "#" + value not in palette:
                found.append(f"{path.relative_to(root)}:{n} #{value}")

print(f"couleurs hors charte : {len(found)} (plafond {MAX})")
if "--liste" in sys.argv:
    print("\n".join(found))
if len(found) > MAX:
    print("Nouvelle couleur hors charte : prendre une couleur de tools/charte/palette.txt (voir --liste).")
    sys.exit(1)
if len(found) < MAX:
    print(f"Le plafond peut descendre à {len(found)}.")
