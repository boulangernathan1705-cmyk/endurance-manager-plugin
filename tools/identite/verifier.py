# Contrôle d'identité : le plugin s'appelle Endurance Manager / EM, partout. Échoue si l'ancien nom (« FMT »,
# « companion », toutes casses) apparaît dans un fichier suivi par Git hors des exceptions justifiées d'exceptions.txt.
# Ignorés : les images en data: (base64) et l'identifiant minuscule `fmt` (fonction de mise en forme). Lancer :
#   python tools/identite/verifier.py
import fnmatch
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FORMER = re.compile(r"fmt|companion", re.IGNORECASE)
DATA_URI = re.compile(r"data:[a-z/+.-]+;base64,[A-Za-z0-9+/=]+")
FORMAT_HELPER = re.compile(r"(?<![A-Za-z0-9_])fmt(?![A-Za-z0-9_])")


def exceptions():
    rules = []
    with open(os.path.join(ROOT, "tools", "identite", "exceptions.txt"), encoding="utf-8") as f:
        for n, line in enumerate(f, 1):
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            parts = [p.strip() for p in line.split("|")]
            if len(parts) != 4 or not parts[2] or not parts[3]:
                sys.exit(f"exceptions.txt:{n} : il faut « fichier | texte | pourquoi | quand la retirer »")
            rules.append({"glob": parts[0], "text": parts[1], "line": n, "used": False})
    return rules


def main():
    rules = exceptions()
    files = subprocess.run(["git", "ls-files", "-z"], cwd=ROOT, capture_output=True, check=True).stdout.decode("utf-8").split("\0")
    found = []
    for path in filter(None, files):
        full = os.path.join(ROOT, path)
        if not os.path.isfile(full):
            continue
        name_hit = FORMER.search(path)
        try:
            text = open(full, encoding="utf-8").read()
        except (UnicodeDecodeError, OSError):
            text = ""
        lines = [(0, path)] if name_hit else []
        lines += [(i, l) for i, l in enumerate(text.splitlines(), 1)]
        for i, line in lines:
            clean = FORMAT_HELPER.sub("", DATA_URI.sub("", line))
            if not FORMER.search(clean):
                continue
            rule = next((r for r in rules if fnmatch.fnmatch(path, r["glob"]) and (not r["text"] or r["text"] in line)), None)
            if rule:
                rule["used"] = True
            else:
                found.append(f"{path}:{i or 'nom du fichier'} : {clean.strip()[:160]}")
    unused = [f"exceptions.txt:{r['line']} ({r['glob']}) ne sert plus : la retirer" for r in rules if not r["used"]]
    for line in found + unused:
        print(line)
    if found or unused:
        print(f"\nIdentité : {len(found)} mention(s) de l'ancien nom hors exceptions, {len(unused)} exception(s) inutile(s). Voir docs/identite-em.md.")
        return 1
    print(f"Identité : aucune mention de l'ancien nom hors des {len(rules)} exceptions justifiées.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
