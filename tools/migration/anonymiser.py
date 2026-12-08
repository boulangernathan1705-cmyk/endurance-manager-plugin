"""Fabrique une configuration de test anonymisée à partir du rapport de migration d'un pilote (dossier de sauvegarde
contenant journal.json et les copies NNNN-*). Usage : python -I anonymiser.py <dossier-sauvegarde> <dossier-sortie>

Garde ce que la migration lit (rôles, numéros de boutons, formules, noms descriptifs Stream Deck, réglages du moteur) ;
remplace ce qui identifie le pilote ou son matériel : noms et identifiants des périphériques, chemins Windows, GUID
(remplacés par des GUID fictifs stables, les liens entre pages restent justes), images des touches Stream Deck.
Les fichiers d'origine ne sont jamais modifiés. La sortie est à relire avant tout commit."""
import hashlib, json, os, re, sys, uuid

GUID = re.compile(r'[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}')
DEVICE_KEYS = {'ControllerName', 'CustomName', 'InterfacePath', 'DeviceName', 'Device', 'InstanceName', 'ProductName'}
NUMBER_KEYS = {'ProductId', 'VendorID'}
devices = {}

def fake_guid(match):
    g = match.group(0)
    f = str(uuid.UUID(hashlib.sha256(('em-anonyme:' + g.lower()).encode()).hexdigest()[:32]))
    return f.upper() if g.isupper() else f

def device(name):
    if name not in devices:
        devices[name] = 'Périphérique ' + chr(ord('A') + len(devices))
    return devices[name]

def clean(token, key=None):
    if isinstance(token, dict):
        return {k: clean(v, k) for k, v in token.items()}
    if isinstance(token, list):
        return [clean(v, key) for v in token]
    if isinstance(token, str):
        if key == 'Image':
            return ''
        if key in ('Utc', 'LastUsed', 'Date'):
            return '2026-01-01T00:00:00Z'
        if key in DEVICE_KEYS and token:
            return device(token)
        if token in devices:
            return devices[token]
        return GUID.sub(fake_guid, token)
    if key in NUMBER_KEYS and isinstance(token, int):
        return 1000 + (token % 7)
    return token

def main(src, out):
    journal = json.load(open(os.path.join(src, 'journal.json'), encoding='utf-8-sig'))
    count = 0
    for f in journal['files']:
        if not f.get('Backup'):
            continue
        path = f['Path'].replace('\\', '/')
        if '/SimHub/' in path:
            rel = 'SimHub/' + path.split('/SimHub/', 1)[1]
        elif '/StreamDeck/' in path:
            rel = 'StreamDeck/' + GUID.sub(fake_guid, path.split('/StreamDeck/', 1)[1])
        else:
            raise SystemExit('Chemin inattendu : ' + path)
        raw = open(os.path.join(src, f['Backup']), 'rb').read()
        bom = raw.startswith(b'\xef\xbb\xbf')
        text = raw.decode('utf-8-sig')
        data = clean(json.loads(text))
        indented = '\n' in text
        body = json.dumps(data, ensure_ascii=False, indent=2 if indented else None, separators=None if indented else (',', ':'))
        dest = os.path.join(out, rel)
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        with open(dest, 'wb') as w:
            w.write((b'\xef\xbb\xbf' if bom else b'') + body.encode('utf-8'))
        count += 1
    print(count, 'fichiers écrits ; périphériques remplacés :', len(devices))

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
