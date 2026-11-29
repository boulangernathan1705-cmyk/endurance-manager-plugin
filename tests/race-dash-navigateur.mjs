// Race Dash V4.8 dans un vrai navigateur (Playwright, Chromium), servi comme par le plugin : /etat?raceDash=1 rend
// des trames au format de RaceDashFeed.cs, que le test fait varier comme en jeu (valeurs manquantes, télémétrie
// perdue, rotary inconnu, Toyota dont l'état moteur passe à 0). Vérifie que la géométrie ne bouge pas, que le rotary
// reste affiché, la barre de batterie (pleine, couleurs, flèches), l'anti-clignotement, le résumé de tour et la démo.
//   node tests/race-dash-navigateur.mjs [--photos <dossier>]
// Playwright vient de NODE_PATH (CI) ou d'une installation globale ; jamais ajouté au dépôt.
import {createServer} from 'node:http';
import {readFileSync, mkdirSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {dirname, join} from 'node:path';
import {createRequire} from 'node:module';

const require = createRequire(import.meta.url);
const {chromium} = require('playwright');
const here = dirname(fileURLToPath(import.meta.url));
const page = readFileSync(process.env.RACE_DASH_HTML || join(here, '..', 'src', 'ecran', 'race-dash.html'));
const args = process.argv.slice(2);
const photos = args.includes('--photos') ? args[args.indexOf('--photos') + 1] : null;
if (photos) mkdirSync(photos, {recursive: true});

let failures = 0, passed = 0;
const is = (ok, what) => { if (ok) passed++; else { failures++; console.log('ÉCHEC ' + what); } };

// ---- a plugin frame (RaceDashFeed.Publish), Toyota GR010 by default ----
const KEYS = ['tc', 'cut', 'slip', 'abs', 'map', 'arbF', 'arbR', 'migration', 'bb'];
function frame(o = {}) {
  const car = o.car ?? {id: 'Toyota GR010', cls: 'LMH', hybrid: true, ve: true, max: {tc: 11, cut: 11, slip: 11, abs: 0, map: 10, arbF: 5, arbR: 5, migration: 5, bb: 1}};
  car.capabilities = KEYS.filter(k => car.max[k] > 0);
  const wheel = i => ({t: [90, 90, 90], opt: 92, wear: 80 - i, b: 400, pressure: 165, flat: false, off: false});
  return {
    nodata: false, sessionKey: o.sessionKey ?? 'S1',
    car: {brakeMax: 850, rpmSource: 'LMU max', ...car},
    sess: {type: 'COURSE', lap: 10, left: 3600, clock: '14:00', track: 30, air: 20, wet: 'SEC', tl: {steps: 1, per: 5}, night: false, light: .9, driver: 'Pilote', setup: 'Course', position: 3, classPosition: 2},
    rots: o.rots ?? [{name: 'Multi', pos: 3, n: 12, label: 'TC', widget: 'tc'}], rotHl: null,
    hyb: car.hybrid ? {soc: 'soc' in o ? o.soc : 60, flow: o.flow ?? 'deploy', mapText: o.mapText ?? '60 kW'} : null,
    elec: {tc: 'tc' in o ? o.tc : 5, cut: 3, slip: 4, abs: null, map: 3, mapText: o.mapText ?? (car.hybrid ? '60 kW' : null), arbF: 2, arbR: 1, migration: 2, bb: 52.5},
    tyres: {cmp: ['Medium', 'Medium'], opt: null, sets: 8, w: [0, 1, 2, 3].map(wheel)},
    times: {best: 100, last: o.last ?? 101, abs: 99, cur_s: 2, secs: [{t: 30, d: -.1, st: 'pb', inv: false}, {}, {}], lastInv: false, lastApprox: !!o.approx, inv: false},
    stint: null,
    energy: {ve: 70, veAvg: 4, veN: 5, veProvisional: false, fuel: 50, fuelMax: 110, fuelAvg: 3, fuelN: 5, fuelProvisional: false},
    flags: {}, pit: null,
    fast: {et: 1, spd: 200, gear: 4, rpm: 7000, maxRpm: null, engineMax: 8000, ledRpm: [], ledColors: [], delta: -.1, cur: 40, est: 100.5, tcOn: false, absOn: false},
    lapSummary: o.lapSummary ?? null,
  };
}

let current = frame(), actions = [], prefs = {leds: null};
const server = createServer((req, res) => {
  const url = new URL(req.url, 'http://localhost');
  if (url.pathname === '/ecran/race-dash.html') { res.writeHead(200, {'content-type': 'text/html; charset=utf-8'}); res.end(page); return; }
  if (url.pathname === '/etat' && url.search === '?raceDash=1') { res.writeHead(200, {'content-type': 'application/json'}); res.end(JSON.stringify(current)); return; }
  if (url.pathname === '/etat' && url.search === '?raceDashFast=1') { res.writeHead(200, {'content-type': 'application/json'}); res.end('{"nodata":true}'); return; }
  if (url.pathname === '/etat' && url.search === '?raceDashPrefs=1') { res.writeHead(200, {'content-type': 'application/json'}); res.end(JSON.stringify(prefs)); return; }
  if (url.pathname === '/action') { let b = ''; req.on('data', d => b += d); req.on('end', () => { actions.push(JSON.parse(b)); res.writeHead(200); res.end('{"ok":true}'); }); return; }
  res.writeHead(404); res.end();
});
await new Promise(r => server.listen(0, '127.0.0.1', r));
const base = `http://localhost:${server.address().port}`;

const browser = await chromium.launch();
const tab = await browser.newPage({viewport: {width: 1280, height: 750}});
const errors = [];
tab.on('pageerror', e => errors.push(e.message));
await tab.goto(base + '/ecran/race-dash.html');
const wait = ms => tab.waitForTimeout(ms);
await wait(600);
const boxes = () => tab.evaluate(() => Object.fromEntries(['rots', 'tyres', 'elec', 'hyb', 'core', 'times', 'energy'].map(id => {
  const e = document.getElementById(id); const r = e.getBoundingClientRect();
  return [id, getComputedStyle(e).display === 'none' ? 'caché' : [r.x, r.y, r.width, r.height].map(Math.round).join(',')];
})));
const text = sel => tab.$eval(sel, e => e.textContent.trim());
const svgAttr = (sel, a) => tab.$eval(sel, (e, a) => e.getAttribute(a), a);
const shot = async name => { if (photos) await tab.screenshot({path: join(photos, name + '.png')}); };

// 1. Géométrie stable : rotary inconnu, valeurs manquantes, Toyota état moteur 0, télémétrie perdue 1,5 s.
const ref = await boxes();
is(ref.rots !== 'caché' && ref.hyb !== 'caché', 'rotary et bloc hybride affichés pour la Toyota');
const variants = [
  {rots: [{name: 'Multi', pos: null, n: 12, label: '', widget: null}]},
  {soc: null, flow: 'unknown', mapText: null, tc: null},
  {flow: 'unknown'},
];
for (const v of variants) { current = frame(v); await wait(300); const b = await boxes(); is(JSON.stringify(b) === JSON.stringify(ref), 'géométrie identique avec ' + JSON.stringify(v) + ' : ' + JSON.stringify(b)); }
current = {nodata: true}; await wait(1500);
is(JSON.stringify(await boxes()) === JSON.stringify(ref), 'géométrie identique pendant une perte de télémétrie');
is(await text('#rots .rot .k') === 'Multi', 'nom du rotary gardé pendant la perte de télémétrie');
await shot('perte-telemetrie');
current = frame(); await wait(300);
is(JSON.stringify(await boxes()) === JSON.stringify(ref), 'géométrie identique au retour de la télémétrie');

// 2. Rotary : nom, position, fonction, valeur réelle ; inconnu = neutre, jamais caché.
current = frame({rots: [{name: 'Multi', pos: 3, n: 12, label: 'TC', widget: 'tc'}]}); await wait(300);
is(await text('#rots .rot .ps') === 'P3/12' && await text('#rots .rot .lb') === 'TC' && await text('#rots .rot .gv') === '5', 'rotary : position, fonction et valeur du réglage');
current = frame({rots: [{name: 'Multi', pos: null, n: 12, label: '', widget: null}]}); await wait(300);
is(await text('#rots .rot .ps') === '?/12' && await text('#rots .rot .lb') === '—', 'rotary inconnu : information neutre');
// Highlight on change only, about 2.5 s.
current = frame({rots: [{name: 'Multi', pos: 3, n: 12, label: 'TC', widget: 'tc'}]}); await wait(300);
current = frame({rots: [{name: 'Multi', pos: 4, n: 12, label: 'ABS', widget: 'abs'}]}); await wait(400);
is(await tab.$eval('#rots .rot', e => e.classList.contains('hl')), 'surlignage au changement de position');
await wait(2600);
is(!(await tab.$eval('#rots .rot', e => e.classList.contains('hl'))), 'surlignage terminé après environ 2,5 s');
is(await text('#rots .rot .lb') === 'ABS' && await text('#rots .rot .gv') === '—', 'réglage absent de la voiture (ABS Toyota) : « — »');
for (const n of [0, 1, 2, 3, 4]) {
  current = frame({rots: Array.from({length: n}, (_, i) => ({name: 'R' + (i + 1), pos: 1 + i, n: 12, label: 'P' + (i + 1), widget: null}))}); await wait(300);
  const count = await tab.$$eval('#rots .rot', e => e.length);
  const shown = (await boxes()).rots !== 'caché';
  is(count === n && shown === (n > 0), `${n} rotary(s) affiché(s)`);
  if (n === 4) await shot('quatre-rotaries');
}

// 3. Batterie : barre pleine, remplissage = charge, couleur et flèches = flux.
current = frame(); await wait(300);
is(await tab.$('#hybCellClip') === null && await tab.$$eval('#hybBattery > rect', r => r.length) === 3, 'barre de batterie sans cellules');
for (const soc of [0, 25, 50, 75, 100]) {
  current = frame({soc, flow: 'idle'}); await wait(250);
  const w = Number(await svgAttr('#hybBatteryFill', 'width'));
  is(Math.abs(w - 174 * soc / 100) < .5, `batterie ${soc} % : largeur ${w}`);
}
const flowCase = async (flow, wantColor, arrows, mirrored, dashed) => {
  current = frame({soc: 60, flow}); await wait(600);
  const fill = await svgAttr('#hybBatteryFill', 'fill'), vis = await svgAttr('#hybBatteryFlow', 'visibility');
  const tr = await svgAttr('#hybBatteryFlow', 'transform') || '', dash = await tab.$eval('#hybBattery > rect:last-of-type', e => e.getAttribute('stroke-dasharray'));
  is(fill.toLowerCase() === wantColor && (vis === 'visible') === arrows && tr.includes('scale(-1') === mirrored && (dash === '5 4') === dashed,
    `flux ${flow} : remplissage ${fill}, flèches ${vis}, ${tr}, contour ${dash}`);
};
await flowCase('deploy', '#38b6ff', true, true, false);
await shot('batterie-decharge');
await flowCase('regen', '#41e07f', true, false, false);
await shot('batterie-recharge');
await flowCase('idle', '#c3cdd1', false, false, false);
await flowCase('unknown', '#56646a', false, false, true);
current = frame({soc: null, flow: 'unknown'}); await wait(300);
is(await svgAttr('#hybBatteryEmpty', 'fill') === 'url(#hybHatch)' && await text('#hybSvg text') === '—', 'niveau indisponible : hachuré, « — », jamais vide');
await shot('batterie-indisponible');
// Anti-flicker: deploy/regen alternating every frame never reaches the screen as a blink.
current = frame({soc: 60, flow: 'deploy'}); await wait(500);
const seen = new Set();
for (let i = 0; i < 12; i++) { current = frame({soc: 60, flow: i % 2 ? 'regen' : 'deploy'}); await wait(110); seen.add(await svgAttr('#hybBatteryFill', 'fill')); }
is(seen.size === 1, 'pas de clignotement sur des transitions rapides : ' + [...seen].join(' '));
current = frame({soc: 60, flow: 'regen'}); await wait(600);
is((await svgAttr('#hybBatteryFill', 'fill')).toLowerCase() === '#41e07f', 'un vrai changement passe en moins de 0,6 s');
is(await text('#hybSvg text:nth-of-type(2)') === '60 kW', 'kW du réglage sélectionné à droite');

// 4. Voitures : GT3 sans bloc hybride ni « Carto », LMH thermique sans batterie.
current = frame({sessionKey: 'GT3', car: {id: 'Ferrari 296 LMGT3', cls: 'GT3', hybrid: false, ve: true, max: {tc: 12, cut: 8, slip: 0, abs: 12, map: 0, arbF: 7, arbR: 7, migration: 0, bb: 1}}, rots: []}); await wait(400);
is((await boxes()).hyb === 'caché' && !(await tab.$eval('#elec', e => e.textContent)).includes('Carto'), 'GT3 : ni hybride ni case Carto');
is(await tab.$$eval('#cells .cell', c => c.map(x => x.querySelector('.k').textContent).join(',')) === 'TC,TC Cut,ABS', 'GT3 : TC, TC Cut, ABS');
await shot('gt3');
current = frame({sessionKey: 'LMH0', car: {id: 'Glickenhaus SCG 007', cls: 'LMH', hybrid: false, ve: true, max: {tc: 11, cut: 11, slip: 11, abs: 0, map: 0, arbF: 5, arbR: 5, migration: 0, bb: 1}}}); await wait(400);
is((await boxes()).hyb === 'caché', 'LMH thermique : pas de batterie');

// 5. Résumé de tour : mesuré « ≈ » puis officiel pour le même tour, sans relancer l'affichage.
current = frame({sessionKey: 'LAP'}); await wait(300);
current = frame({sessionKey: 'LAP', lapSummary: {n: 10, t: 101.234, inv: false, pit: false, approx: true, d: null, fuelOnly: false}}); await wait(300);
is((await text('#lsT')).startsWith('≈'), 'résumé : temps mesuré marqué « ≈ »');
current = frame({sessionKey: 'LAP', lapSummary: {n: 10, t: 101.2, inv: false, pit: false, approx: false, d: .2, ve: 4.1, fu: 2.9, wr: .8, fuelOnly: false}}); await wait(300);
is(await text('#lsT') === '1:41.200' && await text('#lsE') === '4.10', 'résumé : temps officiel et consommation reçus après coup');
current = frame({sessionKey: 'LAP', lapSummary: {n: 11, t: 103, inv: true, pit: false, approx: false, d: null, fuelOnly: false}}); await wait(300);
is((await text('#lsN')).includes('invalide') && await text('#lsD') === '', 'résumé : tour invalide, sans écart');
await shot('resume-invalide');

// 6. LEDs : préférence envoyée au plugin.
await tab.click('#ledToggle'); await wait(200);
is(actions.some(a => a.do === 'raceDashLeds' && a.on === true), 'préférence LED enregistrée dans le plugin');

// 7. Démo : chaque voiture et chaque scénario sans erreur, géométrie gauche stable sur les scénarios de pannes.
current = {nodata: true}; await wait(1400);
await tab.evaluate(() => switchDemo(true));
const cars = await tab.$$eval('#demoCar option', o => o.length), scenarios = await tab.$$eval('#demoScenario option', o => o.map(x => x.textContent));
for (let c = 0; c < cars; c++) for (let s = 0; s < scenarios.length; s++) {
  await tab.selectOption('#demoCar', String(c)); await tab.selectOption('#demoScenario', String(s)); await wait(120);
}
for (const name of ['Perte de télémétrie intermittente', 'Valeurs manquantes irrégulières', 'Rotary inconnu au démarrage']) {
  await tab.selectOption('#demoCar', '0'); await tab.selectOption('#demoScenario', String(scenarios.indexOf(name)));
  await wait(200); const first = await boxes(); let same = true;
  for (let i = 0; i < 10; i++) { await wait(500); same &&= JSON.stringify(await boxes()) === JSON.stringify(first); }
  is(same, 'démo « ' + name + ' » : géométrie stable');
  await shot('demo-' + scenarios.indexOf(name));
}
is(errors.length === 0, 'aucune erreur de page : ' + errors.slice(0, 3).join(' | '));

await browser.close(); server.close();
console.log(failures === 0 ? `OK    Race Dash navigateur : ${passed} vérifications` : `ÉCHEC Race Dash navigateur : ${failures} sur ${passed + failures}`);
process.exit(failures === 0 ? 0 : 1);
