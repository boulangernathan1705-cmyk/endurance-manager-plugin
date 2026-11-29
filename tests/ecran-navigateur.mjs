// L'écran du plugin (src/ecran/index.html) dans un vrai navigateur (Chromium, Playwright), avec un faux plugin :
// chaque page s'affiche sans erreur et sans barre de défilement horizontale à 1280 et 860 px de large, une lecture
// /etat qui ne répond pas est abandonnée (l'écran ne gèle pas), un double clic n'envoie l'action qu'une fois, une
// action jamais renvoyée toute seule, le suivi de configuration et le QR code du mur (relu par jsQR s'il est installé).
//   node tests/ecran-navigateur.mjs [--photos dossier]
// Rien de SimHub ni de LMU ici : ce test ne remplace pas les essais sur le PC (docs/tests-manuels-0.3.0.md).
import { createServer } from 'node:http';
import { readFileSync, mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import assert from 'node:assert/strict';

const require = createRequire(import.meta.url);
let chromium;
try { ({ chromium } = require('playwright')); } catch { console.log('Playwright absent : test navigateur sauté.'); process.exit(0); }
let jsQR = null;
try { jsQR = require('jsqr'); } catch { }

const root = new URL('../src/ecran/', import.meta.url);
const photos = process.argv.includes('--photos') ? process.argv[process.argv.indexOf('--photos') + 1] : null;
// --hauteur 2200: taller pages for the photos (the whole page in one picture).
const height = process.argv.includes('--hauteur') ? +process.argv[process.argv.indexOf('--hauteur') + 1] : 820;

const rows = [
  { id: 'pit.fuel', family: 'Stand', group: 'Carburant', label: 'Carburant +', kind: 0, ready: null, on: true, buttons: ['Bouton 3'], role: 'r1' },
  { id: 'car.tc', family: 'Voiture', group: 'Aides', label: 'TC +', kind: 1, ready: false, on: true, buttons: [], role: 'r2' },
  { id: 'car.abs', family: 'Voiture', group: 'Aides', label: 'ABS +', kind: 1, ready: true, on: true, buttons: [], role: 'r3' },
  { id: 'cam.next', family: 'Caméra', group: 'Vues', label: 'Caméra suivante', kind: 1, ready: false, on: false, buttons: [], role: 'r4' },
];
const state = (over = {}) => Object.assign({
  version: '0.3.0', build: '0.3.0-beta.1', update: null, commit: 'abc1234',
  upd: { changes: [], phase: null, error: null, checkedOk: true, checkError: null, manual: false, channel: 'stable', rollback: true, last: 'Version 0.3.0 installée et vérifiée.' },
  installed: [], go: { n: 0, page: null }, guideDone: true, guideFinished: true,
  setup: { dash: { at: '2026-11-28 21:10', stale: false }, deck: { at: '2026-11-28 21:12', stale: false }, deckImported: { at: '2026-11-28 21:15', stale: true } },
  deck: { app: '7.6.1', appOk: true, running: true, plugin: '1.4.2', simhub: '9.13.7', simhubOk: true, installer: true, exported: '28/11 21:14', fingerprint: 'aaaaaaaaaaaa' },
  sync: { waiting: 2, held: 1, lastSent: '28/11 20:58', lastRefusal: null, reports: { on: true, waiting: 3, held: 0, refused: 1, lastRefusal: '(403) module coupé', lastSent: '20:40' } },
  perf: { on: true, startedAt: '2026-11-28 21:00:00', stoppedAt: null, seconds: 1260, cores: 16,
    simhub: { cpuAllCores: 5.78, cpuOneCore: 92.5, gen0: 17937, gen1: 412, gen2: 9 },
    plugin: { measuredMsPerSecond: 1.42, measuredOneCore: 0.14, shareOfSimhub: 1.5, threads: [{ name: 'lecture du jeu', cpuOneCore: 0.21 }] },
    memory: { privateFirst: 580.2, privateAvg: 584.9, privateMax: 590.4, privateLast: 585.6, privatePerHour: 15.4, managedFirst: 120.1, managedMax: 160.3, managedLast: 131.2, minutes: [[0, 580.2, 120.1], [1, 582, 125]] },
    reading: { drivingSeconds: 840, hz: 9.98 },
    counters: [{ name: 'API LMU : toutes les requêtes', total: 431, perHour: 1849 }, { name: 'API LMU · garage/UIScreen/RepairAndRefuel', total: 10, perHour: 42 }, { name: 'Partage · octets envoyés', total: 485000, perHour: 2080000 }],
    queues: [{ name: "séances en attente d'envoi", last: 0, max: 1, avg: 0.2 }],
    parts: [
    { name: '0 lecture complète (en piste)', count: 12600, avg: 0.116, min: 0.012, p50: 0.081, p95: 0.24, p99: 0.48, max: 11.06 },
    { name: '8a écran · construire l\'état · léger + commandes sans la liste', count: 266, avg: 3.2, min: 1.1, p50: 2.9, p95: 6.1, p99: 9.8, max: 12.4 },
    { name: '9a commandes FMT · attente du fil de SimHub', count: 120, avg: 21.3, min: 0.4, p50: 18.2, p95: 61.5, p99: 151.2, max: 193.6 }] },
  site: { state: 'ok', title: 'Connecté', detail: 'Max · FMT · endurance-manager.app · dernier envoi à 20:58', linked: true, verified: true, status: 'ok', checkedAt: '21:00', origin: 'https://endurance-manager.app' },
  game: { state: 'idle', title: 'Ouvert', detail: 'Au menu ou au garage' },
  modules: { relais: true, profils: true, bb: true, mur: true, memo: true, equipe: true, dev: true },
  laps: 12, dashboards: [{ key: 'blackbox', present: true }, { key: 'banner', present: true }, { key: 'column', present: false }],
  deckDiagnostic: { wiper: 0, garageLevel: 4, garageText: '80 kW', regenSource: 'lu en sortie des stands à 20:51:12', regenNote: 'LMU met à jour la recharge au stand et en sortie des stands seulement.', rawRegen: 0, motorState: 2 },
  bb: { running: true, pending: false, status: 'Démarré', buttons: { busy: false, status: null, backup: null }, page: {
    rows, version: '0.5', writes: true, test: null, checks: [{ ok: true, text: 'Commandes lues' }],
    lmu: { connected: true, menu: true, version: '1.2', readOnly: null, notice: null },
    mapper: { ready: true, roles: 40, status: null }, output: { usable: true, name: 'vJoy 1', bridge: false }, prepare: { summary: null, busy: false, log: [] } } },
  mur: { running: true, address: 'http://192.168.1.23:8686/?k=AbCdEfGhJk', local: 'http://localhost:8686/', network: 'http://192.168.1.23:8686/?k=AbCdEfGhJk', serving: 1, status: 'Mur prêt.' },
  memo: 'Dernière séance : Le Mans, 18 tours.', equipe: 'Partage actif · dernier envoi à 21:00:01', dev: 'Journal en cours.', recording: false, record: 'Coupé.',
  profiles: { car: 'Porsche 963', track: 'Le Mans', tracks: ['Le Mans'], here: 'Le Mans', other: false, driving: false, active: 'Sec', wet: 0, notes: [],
    applying: null, result: 'partiel', resultMs: 2300, savedAt: '20:59:01', saveError: null, loadNote: null,
    slots: [{ i: 0, name: 'Sec', active: true, drive: [{ k: 'TC', v: '5' }, { k: 'ABS', v: '4' }], pit: [] }, { i: 1, name: 'Inter', active: false, drive: [], pit: [] }, { i: 2, name: 'Pluie', active: false, drive: [], pit: [] }] },
}, over);

// The fake plugin: /etat answers the current state (or hangs when asked to), /action records what it got.
let current = state(), hang = false, visit = 0;
const actions = [];
const server = createServer((req, res) => {
  const url = new URL(req.url, 'http://x');
  if (url.pathname === '/etat') {
    if (hang) return; // never answered: the page must give up by itself
    res.writeHead(200, { 'content-type': 'application/json' }); res.end(JSON.stringify(current)); return;
  }
  if (url.pathname === '/action') {
    let body = ''; req.on('data', (c) => { body += c; });
    req.on('end', () => { const a = JSON.parse(body); actions.push(a); setTimeout(() => { res.writeHead(200, { 'content-type': 'application/json' }); res.end(JSON.stringify({ ok: true })); }, a.do === 'slow' ? 400 : 150); });
    return;
  }
  const file = url.pathname === '/' ? 'index.html' : url.pathname.slice(1);
  try { const data = readFileSync(new URL(file, root)); res.writeHead(200, { 'content-type': file.endsWith('.html') ? 'text/html; charset=utf-8' : file.endsWith('.svg') ? 'image/svg+xml' : 'image/jpeg' }); res.end(data); }
  catch { res.writeHead(404); res.end(); }
});
await new Promise((r) => server.listen(0, '127.0.0.1', r));
const base = `http://127.0.0.1:${server.address().port}/`;
// A new address each time (only the # changing would not reload the page).
const at = (hash) => `${base}?v=${++visit}#${hash}`;

const browser = await chromium.launch();
const failures = [];
const check = (ok, text) => { console.log((ok ? 'OK    ' : 'ÉCHEC ') + text); if (!ok) failures.push(text); };
try {
  const pages = ['home', 'relais', 'profils', 'bb', 'deck', 'mur', 'memo', 'equipe', 'site', 'diagnostic', 'guide', 'dev', 'souci', 'maj'];
  for (const width of [1280, 860]) {
    const page = await browser.newPage({ viewport: { width, height } });
    const errors = [];
    page.on('pageerror', (e) => errors.push(e.message));
    page.on('console', (m) => { if (m.type() === 'error' && !/favicon|404/.test(m.text())) errors.push(m.text()); });
    for (const name of pages) {
      await page.goto(at(name));
      await page.waitForFunction(() => !document.querySelector('#main .empty') || document.querySelector('#main .page'), null, { timeout: 5000 });
      await page.waitForTimeout(250);
      const wide = await page.evaluate(() => { const m = document.querySelector('main'); return m.scrollWidth - m.clientWidth; });
      check(wide <= 1 && !errors.length, `${name} à ${width} px : ${wide <= 1 ? 'pas de défilement horizontal' : 'déborde de ' + wide + ' px'}${errors.length ? ' · erreurs : ' + errors.join(' | ') : ''}`);
      errors.length = 0;
      if (photos) { mkdirSync(photos, { recursive: true }); await page.screenshot({ path: `${photos}/${name}-${width}.png` }); }
    }
    await page.close();
  }

  const page = await browser.newPage({ viewport: { width: 1280, height: 820 } });
  await page.goto(at('home'));
  await page.waitForSelector('#main .page');
  // Setup: dash confirmed, deck steps « à refaire » (profile exported again since the import).
  const home = await page.textContent('#main');
  check(/Affichage placé/.test(home) && /réimporte/.test(home) && /sur \d+ prêt/.test(home), 'accueil : suivi de configuration (confirmé, à refaire, progression)');
  // « C'est fait » goes to the plugin, once, even on a double click.
  actions.length = 0;
  const done = page.locator('button[data-setup="bb"][data-on="1"]');
  await done.dblclick();
  await page.waitForTimeout(400);
  check(actions.filter((a) => a.do === 'setup' && a.key === 'bb').length === 1, 'double clic sur « C’est fait » : une seule action envoyée');

  // A reading that never comes back is dropped after its deadline, and the screen says so.
  hang = true;
  await page.waitForTimeout(6500);
  const offline = await page.evaluate(() => !!document.querySelector('#main .note[role=alert]'));
  check(offline, '/etat sans réponse : abandonnée après le délai, l’écran prévient (pas de gel)');
  hang = false;
  await page.waitForTimeout(2500);
  check(await page.evaluate(() => !document.querySelector('#main .note[role=alert]')), 'retour du plugin : l’avertissement disparaît');

  // Commands: filters « À configurer » (TC+) and « Sans bouton associé » (TC+, ABS+).
  await page.goto(at('bb'));
  await page.waitForSelector('[data-bbfilter="todo"]');
  await page.click('[data-bbfilter="todo"]');
  let list = await page.textContent('#bblist');
  check(/TC \+/.test(list) && !/ABS \+/.test(list) && !/Carburant/.test(list), 'Commandes : filtre « À configurer »');
  await page.click('[data-bbfilter="nobutton"]');
  list = await page.textContent('#bblist');
  check(/TC \+/.test(list) && /ABS \+/.test(list) && !/Carburant/.test(list), 'Commandes : filtre « Sans bouton associé »');

  // Mur: the QR code says the network address with its key.
  await page.goto(at('mur'));
  await page.waitForSelector('svg.qr');
  if (jsQR) {
    const shot = await page.locator('svg.qr').screenshot();
    const { PNG } = (() => { try { return require('pngjs'); } catch { return {}; } })();
    if (PNG) {
      const png = PNG.sync.read(shot);
      const read = jsQR(new Uint8ClampedArray(png.data), png.width, png.height);
      check(read && read.data === current.mur.network, 'mur : le QR code donne l’adresse réseau avec la clé' + (read ? '' : ' (illisible)'));
    } else console.log('—     pngjs absent : QR relu dans le test de l’encodeur seulement');
  } else console.log('—     jsqr absent : QR non relu ici');

  // « Nouvelle clé » asks a second click before it goes.
  actions.length = 0;
  await page.click('[data-arm="wallKey"]');
  check(actions.length === 0 && await page.isVisible('[data-confirmact="wallKey"]'), 'nouvelle clé : confirmation demandée avant l’envoi');
  await page.click('[data-confirmact="wallKey"]');
  await page.waitForTimeout(300);
  check(actions.some((a) => a.do === 'wallKey'), 'nouvelle clé : envoyée après confirmation');

  // The guide: « Plus tard » is not « Terminer ».
  current = state({ guideDone: false, guideFinished: false });
  await page.goto(`${base}?v=${++visit}`);
  await page.waitForSelector('[data-gclose]');
  actions.length = 0;
  await page.click('[data-gclose]');
  await page.waitForTimeout(300);
  check(actions.some((a) => a.do === 'guideLater') && !actions.some((a) => a.do === 'guideDone'), 'guide : « Plus tard » ne le marque pas terminé');
  await page.close();
} finally {
  await browser.close();
  server.closeAllConnections();
  server.close();
}
if (failures.length) { console.log(`${failures.length} échec(s).`); process.exit(1); }
console.log('Écran du plugin dans le navigateur : OK.');
