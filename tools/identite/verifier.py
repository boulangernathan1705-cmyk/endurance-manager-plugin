# Contrôle d'identité : le plugin s'appelle Endurance Manager / EM, partout. Échoue si l'ancien nom (« FMT »,
# « companion », toutes casses) apparaît hors des exceptions justifiées d'exceptions.txt, dans :
#   - les fichiers suivis par Git (noms et contenus, textes d'interface compris : écran, mur, XAML, C#) ;
#   - les DLL compilées (--dll) : métadonnées de version (produit, société, description, nom de fichier),
#     y compris le moteur de commandes embarqué dans la DLL du plugin ;
#   - les archives (--archive) : ZIP de distribution, profil Stream Deck généré ; noms des entrées, textes,
#     archives et DLL imbriquées.
# Crédits et licences ne sont jamais des anomalies : fichiers d'attribution et lignes de licence sont comptés à part.
# Ignorés : les images en data: (base64) et l'identifiant minuscule `fmt` (fonction de mise en forme). Lancer :
#   python tools/identite/verifier.py [--dll chemin.dll ...] [--archive chemin.zip ...]
import argparse
import fnmatch
import io
import os
import re
import struct
import subprocess
import sys
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FORMER = re.compile(r"fmt|companion", re.IGNORECASE)
DATA_URI = re.compile(r"data:[a-z/+.-]+;base64,[A-Za-z0-9+/=]+")
FORMAT_HELPER = re.compile(r"(?<![A-Za-z0-9_])fmt(?![A-Za-z0-9_])")
# Attributions : jamais des anomalies (obligations de licence, crédits de tiers).
CREDIT_FILES = ["docs/credits.md", "*LICENSE*", "*LICENCE*", "*NOTICE*", "*THIRD-PARTY*", "*third-party*"]
CREDIT_LINE = re.compile(r"copyright|©|\blicen[cs]e\b|\bCC BY|\bSPDX-License|attribution", re.IGNORECASE)
# Une exception sans texte précis (fichier entier) n'est admise que pour l'historique, les tiers, le contrôle lui-même
# et le code de compatibilité dédié (dossiers Legacy et Migration).
WHOLE_FILE_OK = ["docs/*", "maquettes/*", "tools/identite/*", ".claude/*", "*/Legacy/*", "*/Migration/*"]
TEXT_ENTRY = re.compile(r"\.(txt|md|json|cmd|bat|ps1|html?|css|js|mjs|xml|xaml|csv|ini|cfg|yml|yaml)$", re.IGNORECASE)
NESTED_ARCHIVE = re.compile(r"\.(zip|streamDeckProfile|streamDeckPlugin)$", re.IGNORECASE)
REQUIRED_VERSION = {"ProductName": "Endurance Manager", "CompanyName": "Endurance Manager"}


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
            if not parts[1] and not any(fnmatch.fnmatch(parts[0], g) for g in WHOLE_FILE_OK):
                sys.exit(f"exceptions.txt:{n} : exception trop large ({parts[0]}) : nommer le texte exact admis")
            rules.append({"glob": parts[0], "text": parts[1], "line": n, "used": False, "archive": parts[0].startswith("zip:")})
    return rules


class Check:
    def __init__(self, rules):
        self.rules = rules
        self.found, self.credits = [], 0

    def line(self, where, path, text, archive=False, credit_file=False):
        clean = FORMAT_HELPER.sub("", DATA_URI.sub("", text))
        if not FORMER.search(clean):
            return
        if credit_file or CREDIT_LINE.search(text):
            self.credits += 1
            return
        key = "zip:" + path if archive else path
        rule = next((r for r in self.rules if fnmatch.fnmatch(key, r["glob"]) and (not r["text"] or r["text"] in text)), None)
        if rule:
            rule["used"] = True
        else:
            self.found.append(f"{where} : {clean.strip()[:160]}")

    def text(self, label, path, text, archive=False):
        credit = any(fnmatch.fnmatch(path, g) for g in CREDIT_FILES)
        if archive:  # une exception d'archive ne compte que pour les archives qui contiennent ce fichier
            for r in self.rules:
                if r["archive"] and fnmatch.fnmatch("zip:" + path, r["glob"]):
                    r["seen"] = True
        self.line(f"{label}:nom", path, path, archive, credit)
        for i, l in enumerate(text.splitlines(), 1):
            self.line(f"{label}:{i}", path, l, archive, credit)

    def dll(self, label, data):
        tables = version_strings(data)
        if not tables:
            self.found.append(f"{label} : pas de métadonnées de version")
        for n, values in enumerate(tables):
            where = label if len(tables) == 1 else f"{label} (bloc de version {n + 1}/{len(tables)})"
            for key, want in REQUIRED_VERSION.items():
                if values.get(key) != want:
                    self.found.append(f"{where} : {key} = « {values.get(key)} », attendu « {want} »")
            for key, value in values.items():
                if FORMER.search(FORMAT_HELPER.sub("", value)) and not CREDIT_LINE.search(value):
                    self.found.append(f"{where} : {key} = « {value} »")

    def archive(self, label, data):
        try:
            z = zipfile.ZipFile(io.BytesIO(data))
        except zipfile.BadZipFile:
            self.found.append(f"{label} : archive illisible")
            return
        with z:
            for name in z.namelist():
                if name.endswith("/"):
                    self.line(f"{label}/{name}", name, name, archive=True)
                    continue
                body = z.read(name)
                where = f"{label}/{name}"
                if NESTED_ARCHIVE.search(name):
                    self.line(where, name, name, archive=True)
                    self.archive(where, body)
                elif name.lower().endswith((".dll", ".exe")):
                    self.line(where, name, name, archive=True)
                    self.dll(where, body)
                elif TEXT_ENTRY.search(name):
                    self.text(where, name, body.decode("utf-8-sig", errors="replace"), archive=True)
                else:
                    self.line(where, name, name, archive=True)


def version_strings(data):
    """Les StringFileInfo de chaque bloc VS_VERSION_INFO du fichier (le plugin embarque le moteur de commandes)."""
    tables = []
    marker = "VS_VERSION_INFO".encode("utf-16-le")
    start = data.find(marker)
    while start >= 6:
        block = start - 6
        length = struct.unpack_from("<H", data, block)[0]
        values = {}
        inner = data[block:block + length]
        sfi = inner.find("StringFileInfo".encode("utf-16-le"))
        if sfi > 0:
            table_at = sfi - 6
            table_len = struct.unpack_from("<H", inner, table_at)[0]
            pos = align(table_at + 6 + len("StringFileInfo".encode("utf-16-le")) + 2)
            end = table_at + table_len
            while pos + 6 < end:  # chaque StringTable (une par langue)
                st_len = struct.unpack_from("<H", inner, pos)[0]
                if st_len == 0:
                    break
                key_end = utf16_end(inner, pos + 6)
                p = align(key_end + 2)
                st_end = pos + st_len
                while p + 6 < st_end:  # chaque String
                    s_len, v_len, _ = struct.unpack_from("<HHH", inner, p)
                    if s_len == 0:
                        break
                    k_end = utf16_end(inner, p + 6)
                    key = inner[p + 6:k_end].decode("utf-16-le", errors="replace")
                    v_at = align(k_end + 2)
                    value = inner[v_at:v_at + max(0, v_len - 1) * 2].decode("utf-16-le", errors="replace") if v_len else ""
                    values[key] = value.rstrip("\0")
                    p = align(p + s_len)
                pos = align(st_end)
        tables.append(values)
        start = data.find(marker, start + len(marker))
    return tables


def align(n):
    return (n + 3) & ~3


def utf16_end(data, pos):
    while pos + 1 < len(data) and data[pos:pos + 2] != b"\0\0":
        pos += 2
    return pos


def self_test():
    """Une archive piégée : l'ancien nom doit être vu dans un nom d'entrée, un texte et une archive imbriquée ;
    une licence qui le cite ne doit pas l'être."""
    inner = io.BytesIO()
    with zipfile.ZipFile(inner, "w") as z:
        z.writestr("notes.md", "Profil companion")
    outer = io.BytesIO()
    with zipfile.ZipFile(outer, "w") as z:
        z.writestr("FMT.png", b"\x89PNG")
        z.writestr("lisezmoi.txt", "Ancien FMT")
        z.writestr("LICENSE.txt", "Copyright FMT Companion authors")
        z.writestr("ok.txt", "Endurance Manager, fmt(x)")
        z.writestr("profil.streamDeckProfile", inner.getvalue())
    check = Check([])
    check.archive("piege.zip", outer.getvalue())
    expected = ["piege.zip/FMT.png", "piege.zip/lisezmoi.txt:1", "piege.zip/profil.streamDeckProfile/notes.md:1"]
    got = [f.split(" : ")[0] for f in check.found]
    if got != expected or check.credits != 1:
        print(f"Auto-test du contrôle d'identité : attendu {expected} et 1 licence, obtenu {got} et {check.credits}")
        return 1
    print("Auto-test du contrôle d'identité : ancien nom vu (nom, texte, archive imbriquée), licence ignorée.")
    return 0


def main():
    parser = argparse.ArgumentParser(description="Contrôle d'identité Endurance Manager / EM")
    parser.add_argument("--dll", action="append", default=[], help="DLL compilée à contrôler")
    parser.add_argument("--archive", action="append", default=[], help="ZIP ou profil Stream Deck à contrôler")
    parser.add_argument("--auto-test", action="store_true", help="vérifie que le contrôle voit l'ancien nom dans une archive")
    args = parser.parse_args()
    if args.auto_test:
        return self_test()
    rules = exceptions()
    check = Check(rules)

    files = subprocess.run(["git", "ls-files", "-z"], cwd=ROOT, capture_output=True, check=True).stdout.decode("utf-8").split("\0")
    for path in filter(None, files):
        full = os.path.join(ROOT, path)
        if not os.path.isfile(full):
            continue
        try:
            text = open(full, encoding="utf-8").read()
        except (UnicodeDecodeError, OSError):
            text = ""
        check.text(path, path, text)
    for path in args.dll:
        with open(path, "rb") as f:
            check.dll(os.path.basename(path), f.read())
    for path in args.archive:
        with open(path, "rb") as f:
            check.archive(os.path.basename(path), f.read())

    unused = [f"exceptions.txt:{r['line']} ({r['glob']}) ne sert plus : la retirer"
              for r in rules if not r["used"] and (not r["archive"] or r.get("seen"))]
    for line in check.found + unused:
        print(line)
    scope = f"dépôt + {len(args.dll)} DLL + {len(args.archive)} archive(s)"
    if check.found or unused:
        print(f"\nIdentité ({scope}) : {len(check.found)} anomalie(s), {len(unused)} exception(s) inutile(s). Voir docs/identite-em.md.")
        return 1
    print(f"Identité ({scope}) : aucune mention de l'ancien nom hors des {len(rules)} exceptions justifiées"
          f" ({check.credits} ligne(s) de crédits ou licences, jamais des anomalies).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
