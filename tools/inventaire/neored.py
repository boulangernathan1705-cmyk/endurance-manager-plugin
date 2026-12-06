# Inventaire des propriétés « façon NeoRed » publiées par Course.cs : nom NeoRed, nom Endurance Manager (Course.*),
# champ de la vue qui les calcule, et qui les lit dans ce dépôt (écrans, mur, black box, profil Stream Deck).
# Lancer : python tools/inventaire/neored.py [profil Stream Deck décompressé] > docs/inventaire-neored.md
import os, re, sys, subprocess
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
course = open(os.path.join(ROOT, "src", "Course.cs"), encoding="utf-8").read()
canon = dict(re.findall(r'\["([^"]+)"\]\s*=\s*"([^"]+)"', course[course.index("CanonicalNames"):course.index("BuildProperties()")]))
body = course[course.index("static (string, Func<CourseView, object>)[] BuildProperties()"):]
older = body[body.index("Names of older NeoRed versions"):body.index("return list.ToArray();")]
older_names = set(re.findall(r'\("([^"]+)",\s*v\s*=>', older))
fields = {m.group(1): m.group(2).strip() for m in re.finditer(r'\("([^"]+)",\s*v\s*=>\s*(.+?)\),?\s*$', body, re.M)}
files = subprocess.run(["git", "ls-files"], cwd=ROOT, capture_output=True, text=True).stdout.split("\n")
skip = ("src/Course.cs", "src/Convertir un dash NeoRed.ps1", "tools/", "docs/", "maquettes/", "tests/", ".claude/", "enregistrements/", "streamdeck/")
texts = {}
for f in files:
    if f and not f.startswith(skip):
        try: texts[f] = open(os.path.join(ROOT, f), encoding="utf-8").read()
        except Exception: pass
if len(sys.argv) > 1:
    for d, _, names in os.walk(sys.argv[1]):
        for n in names:
            if n.endswith(".json"): texts["streamdeck/profil Racing"] = texts.get("streamdeck/profil Racing", "") + open(os.path.join(d, n), encoding="utf-8", errors="ignore").read()
def users(name):
    pat = re.compile(r"EnduranceManagerPlugin\." + re.escape(name) + r"(?![\w.%])")
    return sorted(f for f, t in texts.items() if pat.search(t))
rows = [(neo, em, fields.get(neo, "(boucle)"), "ancienne" if neo in older_names else "actuelle", users(neo), users(em)) for neo, em in canon.items()]
print("# Inventaire des propriétés « façon NeoRed »\n")
print("Généré par `python tools/inventaire/neored.py <profil Stream Deck décompressé>` : ne pas modifier à la main.\n")
print(f"- {len(rows)} propriétés publiées deux fois : nom NeoRed (`EnduranceManagerPlugin.<nom>`) et nom Endurance Manager (`EnduranceManagerPlugin.Course.…`).")
print(f"- {sum(r[3]=='ancienne' for r in rows)} d'entre elles portent un nom d'une ancienne version de NeoRed.")
print(f"- Lues dans ce dépôt sous le nom NeoRed : {sum(bool(r[4]) for r in rows)} ; sous le nom EM : {sum(bool(r[5]) for r in rows)}.")
print("- Source : `Course.View`, refaite une fois par seconde en roulant (`Course.Update`, mémoire du jeu + API LMU) ; chaque nom")
print("  est un délégué SimHub, calculé seulement quand un dash ou un écran le lit. Coût d'un alias : une entrée de plus dans la")
print("  liste des propriétés de SimHub, aucun calcul.\n")
print("| Nom NeoRed | Nom EM | Calcul | Version NeoRed | Lu (nom NeoRed) | Lu (nom EM) |")
print("| --- | --- | --- | --- | --- | --- |")
for neo, em, field, age, un, ue in rows:
    print(f"| `{neo}` | `{em}` | `{field}` | {age} | {', '.join(un) or '—'} | {', '.join(ue) or '—'} |")
