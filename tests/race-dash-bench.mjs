// Benchmark du Race Dash dans le navigateur : deux versions de la page (par défaut la version du commit de base et
// celle du dépôt), le même flux de trames (10 Hz) et de mouvement (30 Hz), alternées pour ne favoriser aucune.
// Mesure par seconde : temps de script, recalculs de style, mises en page, écritures DOM, et la mémoire JS gagnée.
//   node tests/race-dash-bench.mjs [--avant <ancien.html>] [--apres <nouveau.html>] [--secondes 20] [--tours 2] [--leds]
// Sans --avant : la page du commit fc93c9d^ n'est pas devinée, il faut la donner (git show <ref>:src/ecran/race-dash.html).
// Chromium sous Linux n'est pas le WebView2 du PC : comparer les deux colonnes entre elles, pas aux mesures du PC.
import {createServer} from 'node:http';
import {readFileSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {dirname, join} from 'node:path';
import {createRequire} from 'node:module';

const require = createRequire(import.meta.url);
const {chromium} = require('playwright');
const here = dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const opt = (n, d) => args.includes(n) ? args[args.indexOf(n) + 1] : d;
const pages = {avant: opt('--avant', null), apres: opt('--apres', join(here, '..', 'src', 'ecran', 'race-dash.html'))};
if (!pages.avant) { console.log('Donner --avant <ancien race-dash.html>'); process.exit(2); }
const seconds = Number(opt('--secondes', 20)), rounds = Number(opt('--tours', 2)), leds = args.includes('--leds');

// A realistic moving frame: Toyota, two rotaries (one turning every 3 s), sectors, energy, tyres warming up.
let t0 = Date.now();
function frame() {
  const t = (Date.now() - t0) / 1000, cyc = t % 90;
  return {nodata: false, sessionKey: 'BENCH',
    car: {id: 'Toyota GR010', cls: 'LMH', hybrid: true, ve: true, brakeMax: 850, rpmSource: 'Lovely', max: {tc: 11, cut: 11, slip: 11, abs: 0, map: 10, arbF: 5, arbR: 5, migration: 5, bb: 1}, capabilities: ['tc', 'cut', 'slip', 'map', 'arbF', 'arbR', 'migration', 'bb']},
    sess: {type: 'COURSE', lap: 10 + Math.floor(t / 90), left: 7200 - t, clock: '14:00', track: 30, air: 20, wet: 'SEC', tl: {steps: 1, per: 5}, night: false, light: .9, driver: 'Pilote', setup: 'Course', position: 3, classPosition: 2},
    rots: [{name: 'Multi', pos: 1 + Math.floor(t / 3) % 6, n: 6, label: 'TC', widget: 'tc'}, {name: 'BB', pos: 1, n: 4, label: 'BB', widget: 'bb'}], rotHl: null,
    hyb: {soc: 50 + 30 * Math.sin(t / 7), flow: ['deploy', 'regen', 'idle'][Math.floor(t / 2) % 3], mapText: '60 kW'},
    elec: {tc: 5, cut: 3, slip: 4, abs: null, map: 3, mapText: '60 kW', arbF: 2, arbR: 1, migration: 2, bb: 52.5},
    tyres: {cmp: ['Medium', 'Medium'], opt: null, sets: 8, w: [0, 1, 2, 3].map(i => ({t: [85 + 5 * Math.sin(t + i), 85, 85].map(() => 85 + 5 * Math.sin(t + i)), opt: 92, wear: 80 - t / 60, b: 400 + 200 * Math.abs(Math.sin(t)), pressure: 165, flat: false, off: false}))},
    times: {best: 100, last: 101, abs: 99, cur_s: cyc < 30 ? 1 : cyc < 60 ? 2 : 3, secs: [{t: 30, d: -.1, st: 'pb', inv: false}, {t: cyc > 60 ? 30.4 : null, d: cyc > 60 ? .2 : null, inv: false}, {}], lastInv: false, lastApprox: false, inv: false},
    stint: {counted: 1, pace: 101, paceT: 100.8, ve: 4.2, veT: 4.15, fuel: null, fuelT: null, wear: .85, wearT: .8, tol: {pace: .15, cons: .05, wear: .03}},
    energy: {ve: 70 - t / 30, veAvg: 4.2, veN: 5, veProvisional: false, fuel: 50, fuelMax: 110, fuelAvg: 3, fuelN: 5, fuelProvisional: false},
    flags: {}, pit: null, fast: fast(t), lapSummary: {n: 10 + Math.floor(t / 90), t: 100.5, inv: false, pit: false, approx: false, d: .5, fuelOnly: false}};
}
function fast(t) { return {et: t, spd: 200 + 50 * Math.sin(t), gear: 3 + Math.floor(t) % 4, rpm: 6000 + 1500 * Math.abs(Math.sin(t * 3)), maxRpm: 7600, engineMax: 8000, ledRpm: [6000, 6400, 6800, 7100, 7400], ledColors: ['#00ff00', '#00ff00', '#ffff00', '#ff0000', '#ff0000'], redlineColor: '#0000ff', blinkMs: 100, topGear: 7, delta: -.2 + .3 * Math.sin(t), cur: (t % 90) + 1, est: 100.4, tcOn: Math.sin(t * 5) > .9, absOn: false}; }

let html = '', cached = null, cachedAt = 0;
const server = createServer((req, res) => {
  const u = new URL(req.url, 'http://localhost');
  if (u.pathname === '/ecran/race-dash.html') { res.writeHead(200, {'content-type': 'text/html; charset=utf-8'}); res.end(html); return; }
  if (u.search === '?raceDash=1') { if (Date.now() - cachedAt >= 100) { cached = JSON.stringify(frame()); cachedAt = Date.now(); } res.writeHead(200, {'content-type': 'application/json'}); res.end(cached); return; }
  if (u.search === '?raceDashFast=1') { res.writeHead(200, {'content-type': 'application/json'}); res.end(JSON.stringify({sessionKey: 'BENCH', fast: fast((Date.now() - t0) / 1000 + .02)})); return; }
  if (u.search === '?raceDashPrefs=1') { res.writeHead(200, {'content-type': 'application/json'}); res.end(JSON.stringify({leds})); return; }
  res.writeHead(404); res.end();
});
await new Promise(r => server.listen(0, '127.0.0.1', r));
const base = `http://localhost:${server.address().port}`;
const browser = await chromium.launch();

async function measure(name) {
  html = readFileSync(pages[name]); t0 = Date.now();
  const ctx = await browser.newContext({viewport: {width: 1280, height: 750}});
  const tab = await ctx.newPage();
  await tab.addInitScript(l => { try { localStorage.setItem('em.racedash.leds', l ? '1' : '0'); } catch {} }, leds);
  await tab.goto(base + '/ecran/race-dash.html');
  await tab.waitForTimeout(2000);
  const cdp = await ctx.newCDPSession(tab);
  await cdp.send('Performance.enable');
  await tab.evaluate(() => { window.__mut = 0; new MutationObserver(l => { for (const r of l) window.__mut += r.type === 'childList' ? r.addedNodes.length + r.removedNodes.length : 1; }).observe(document.getElementById('dash'), {subtree: true, childList: true, attributes: true, characterData: true}); });
  const m = async () => Object.fromEntries((await cdp.send('Performance.getMetrics')).metrics.map(x => [x.name, x.value]));
  const a = await m();
  await tab.waitForTimeout(seconds * 1000);
  const b = await m(), mut = await tab.evaluate(() => window.__mut);
  await ctx.close();
  const per = k => (b[k] - a[k]) / seconds;
  return {script: per('ScriptDuration') * 1000, task: per('TaskDuration') * 1000, style: per('RecalcStyleCount'), layout: per('LayoutCount'), layoutMs: per('LayoutDuration') * 1000, dom: mut / seconds, heapKb: (b.JSHeapUsedSize - a.JSHeapUsedSize) / 1024};
}

const runs = {avant: [], apres: []};
for (let r = 0; r < rounds; r++) for (const name of r % 2 ? ['apres', 'avant'] : ['avant', 'apres']) runs[name].push(await measure(name));
await browser.close(); server.close();
const mean = (list, k) => list.reduce((s, x) => s + x[k], 0) / list.length;
const rows = [['script', 'Script (ms/s)'], ['task', 'Tâches totales (ms/s)'], ['style', 'Recalculs de style (/s)'], ['layout', 'Mises en page (/s)'], ['layoutMs', 'Mise en page (ms/s)'], ['dom', 'Écritures DOM (/s)'], ['heapKb', 'Mémoire JS gagnée (Ko)']];
console.log(`Race Dash · ${seconds} s × ${rounds} tour(s) · LEDs ${leds ? 'ON' : 'OFF'}`);
console.log('Mesure'.padEnd(26) + 'avant'.padStart(10) + 'après'.padStart(10) + 'écart'.padStart(9));
const out = {};
for (const [k, label] of rows) {
  const x = mean(runs.avant, k), y = mean(runs.apres, k); out[k] = {avant: x, apres: y};
  console.log(label.padEnd(26) + x.toFixed(1).padStart(10) + y.toFixed(1).padStart(10) + ((x ? (y - x) / x * 100 : 0).toFixed(0) + ' %').padStart(9));
}
if (args.includes('--json')) console.log(JSON.stringify(out));
