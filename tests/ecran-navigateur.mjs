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
  upd: { changes: [], phase: null, error: null, checkedOk: true, checkError: null, manual: false, rollback: true, last: 'Version 0.3.0 installée et vérifiée.' },
  installed: [], go: { n: 0, page: null }, guideDone: true, guideFinished: true, commandMethod:'existing',
  setup: { dash: { at: '2026-11-28 21:10', stale: false }, deck: { at: '2026-11-28 21:12', stale: false }, deckImported: { at: '2026-11-28 21:15', stale: true } },
  deck: { app: '7.6.1', appOk: true, running: true, plugin: '1.4.2', simhub: '9.13.7', simhubOk: true, installer: true, sizes: [
    { key: '15', label: '15 touches', present: true, installed: true, copies: 2, outdated: false, exported: '28/11 21:14' },
    { key: '32', label: 'Stream Deck XL, 32 touches', present: false, installed: false, copies: 0, outdated: false, exported: null }] },
  sync: { waiting: 2, held: 1, lastSent: '28/11 20:58', lastRefusal: null, reports: { on: true, waiting: 3, held: 0, refused: 1, lastRefusal: '(403) module coupé', lastSent: '20:40' } },
  perf: { on: true, scenario: 'B écran secondaire', startedAt: '2026-11-28 21:00:00', stoppedAt: null, seconds: 1260, cores: 16,
    context: { version: '0.3.0 (abc1234)', voiture: 'Porsche 963', circuit: 'Le Mans', 'séance': 'essais 1' },
    simhub: { cpuAllCores: 5.78, cpuOneCore: 92.5, cpuSeconds: 1165.3, cpuSamples: { count: 252, avg: 5.8, p95: 8.1, p99: 11.2, max: 14.9 },
      privateMb: { first: 580.2, last: 585.6, min: 579.9, avg: 584.9, max: 590.4 }, workingSetMb: { first: 700, last: 712, min: 699, avg: 705, max: 720 }, managedMb: { first: 120.1, last: 131.2, min: 110, avg: 125, max: 160.3 },
      threads: { first: 88, last: 90, min: 86, avg: 89, max: 93 }, handles: { first: 3100, last: 3120, min: 3090, avg: 3110, max: 3150 }, privatePerHour: 15.4,
      gc: { gen0: 17937, gen1: 412, gen2: 9, total: 18358, perMinute: 854.1, gen2PerHour: 25.7 } },
    webview: { processes: { first: 6, last: 6, min: 6, avg: 6, max: 7 }, cpuAllCores: { first: 0.4, last: 0.5, min: 0.2, avg: 0.6, max: 2.1 }, privateMb: { first: 210, last: 214, min: 205, avg: 212, max: 230 } },
    plugin: { measuredMsPerSecond: 1.42, shareOfSimhubCpu: 1.5, threads: [{ name: 'lecture du jeu', cpuOneCore: 0.21 }] },
    reading: { states: { 'en piste': 840, 'menus ou garage': 420 }, activeSeconds: 838, mainHz: 9.98, mainLate: 3, mainStalls: 0, watchedSeconds: 300, watchedHz: 29.6, watchedLate: 12 },
    states: { jeu: { 'en piste': 840, 'menus ou garage': 420 }, 'fenêtre SimHub': { 'ouverte, pas au premier plan': 1200, 'réduite': 60 }, 'écran du plugin': { 'page web affichée': 1260 }, partage: { 'connecté, regardé': 300, 'connecté, personne ne regarde': 540 } },
    cost: { measures: 9000, nsPerMeasure: 120, totalMs: 310.5, msPerSecond: 0.246 },
    counters: [{ name: 'API LMU : requêtes', total: 431, perHour: 1849 }, { name: 'API LMU · garage/UIScreen/RepairAndRefuel', total: 10, perHour: 42 }, { name: 'Partage · octets utiles envoyés', total: 485000, perHour: 2080000 }, { name: 'Écran · /etat · diagnostic · bb=1 + diagnostic détaillé', total: 120, perHour: 343 }, { name: 'Lecture · lectures principales en piste', total: 8400, perHour: 24000 }],
    maxima: [{ name: 'Partage · plus gros message complet (octets)', max: 4210 }],
    queues: [{ name: "séances en attente d'envoi", last: 0, max: 1, avg: 0.2 }],
    parts: [
    { name: '0 lecture complète (en piste)', count: 12600, avg: 0.116, min: 0.012, p50: 0.081, p90: 0.2, p95: 0.24, p99: 0.48, max: 11.06 },
    { name: '8 écran · total · diagnostic · bb=1 + diagnostic détaillé', count: 120, avg: 41.2, min: 3.1, p50: 33.4, p90: 70.2, p95: 88.4, p99: 150.2, max: 193.6 },
    { name: '8a écran · construire l\'état · léger + commandes sans la liste', count: 266, avg: 3.2, min: 1.1, p50: 2.9, p90: 5, p95: 6.1, p99: 9.8, max: 12.4 },
    { name: '9a commandes EM · attente du fil de SimHub', count: 120, avg: 21.3, min: 0.4, p50: 18.2, p90: 50, p95: 61.5, p99: 151.2, max: 193.6 },
    { name: '13 API LMU · temps de réponse', count: 431, avg: 2.1, min: 0.6, p50: 1.4, p90: 3.9, p95: 5.2, p99: 12.5, max: 31 }] },
  benchmark:{phase:'idle',scenarios:[{id:'A',name:'Mes affichages',seconds:120,game:'LMU fermé',instructions:'Ouvre Mes affichages'},{id:'D',name:'Mur des stands',seconds:300,game:'LMU en piste',instructions:'Ouvre le mur pilote'}],history:[]},
  site: { state: 'ok', title: 'Connecté', detail: 'Max · Équipe EM · endurance-manager.app · dernier envoi à 20:58', linked: true, verified: true, status: 'ok', checkedAt: '21:00', origin: 'https://endurance-manager.app' },
  game: { state: 'idle', title: 'Ouvert', detail: 'Au menu ou au garage' },
  modules: { relais: true, profils: true, bb: true, mur: true, memo: true, equipe: true, dev: true },
  displays: { config: [], monitors: [{id:'DISPLAY1',number:1,primary:true,width:3440,height:1440,x:0,y:0},{id:'DISPLAY2',number:2,primary:false,width:1280,height:750,x:3440,y:0}], tools: ['wall','rotary','rotary1','rotary2','rotary3','rotary4'].map(id=>({id,available:id==='wall'||id==='rotary',running:false,wanted:false,error:null})) },
  rotary: { config: [], states: [null,null,null,null], captureAvailable: true, capture: {ticket:0,armed:false,property:null} },
  laps: 12, dashboards: [{ key: 'blackbox', present: true }, { key: 'banner', present: true }, { key: 'column', present: false }],
  deckDiagnostic: { wiper: 0, garageLevel: 4, garageText: '80 kW', regenSource: 'lu en sortie des stands à 20:51:12', regenNote: 'LMU met à jour la recharge au stand et en sortie des stands seulement.', rawRegen: 0, motorState: 2 },
  bb: { running: true, pending: false, status: 'Démarré', buttons: { busy: false, status: null, backup: null }, page: {
    rows, version: '0.5', writes: true, test: null, checks: [{ ok: true, text: 'Commandes lues' }],
    lmu: { connected: true, controls: true, menu: true, version: '1.2', readOnly: null, notice: null },
    mapper: { ready: true, roles: 40, status: null }, output: { usable: true, name: 'vJoy 1', bridge: false }, prepare: { summary: null, busy: false, log: [] } } },
  mur: { running: true, address: 'http://192.168.1.23:8686/?k=AbCdEfGhJk', local: 'http://localhost:8686/', network: 'http://192.168.1.23:8686/?k=AbCdEfGhJk', serving: 1, status: 'Mur prêt.' },
  memo: 'Dernière séance : Le Mans, 18 tours.', equipe: 'Partage actif · dernier envoi à 21:00:01', dev: 'Journal en cours.', recording: false, record: 'Coupé.',
  profiles: { car: 'Porsche 963', track: 'Le Mans', tracks: ['Le Mans'], here: 'Le Mans', other: false, driving: false, active: 'Sec', wet: 0, notes: [],
    applying: null, result: 'partiel', resultMs: 2300, savedAt: '20:59:01', saveError: null, loadNote: null,
    slots: [{ i: 0, name: 'Sec', active: true, drive: [{ k: 'TC', v: '5' }, { k: 'ABS', v: '4' }], pit: [] }, { i: 1, name: 'Inter', active: false, drive: [], pit: [] }, { i: 2, name: 'Pluie', active: false, drive: [], pit: [] }] },
}, over);

// The fake plugin: /etat answers the current state (or hangs when asked to), /action records what it got.
let current = state({guideFinished:false}), hang = false, visit = 0;
const actions = [], queries = [];
const server = createServer((req, res) => {
  const url = new URL(req.url, 'http://x');
  if (url.pathname === '/etat') {
    queries.push(url.search);
    if (hang) return; // never answered: the page must give up by itself
    const q=url.searchParams; const perf=current.perf; const next={...current,perf:q.has('perf')||q.has('guided')?perf:perf?.on?{on:true}:null};
    res.writeHead(200, { 'content-type': 'application/json' }); res.end(JSON.stringify(next)); return;
  }
  if (url.pathname === '/action') {
    let body = ''; req.on('data', (c) => { body += c; });
    req.on('end', () => { const a = JSON.parse(body); actions.push(a); let result={ok:true}; if(a.do==='pitReviewApprove'||a.do==='pitReviewPublish'){const row=current.pitProgress?.layouts?.find(r=>r.fingerprint===a.key);if(!row||!a.origin)result={ok:false};else {row.reviewed=true;row.publications={[a.origin]:{revision:2}};result={ok:true,published:true,origin:a.origin,revision:2};}} if(a.do==='pitReviewAdjust'){const row=current.pitProgress?.layouts?.find(r=>r.fingerprint===a.key);if(!row||row.at!==a.at)result={ok:false,message:'Candidat modifié'};else {row.entryAdjustment=a.entry;row.exitAdjustment=a.exit;row.at=new Date(Date.parse(row.at)+1000).toISOString();row.reviewed=false;result={ok:true,at:row.at,entryAdjustment:row.entryAdjustment,exitAdjustment:row.exitAdjustment};}} if(a.do==='commandMethod')current.commandMethod=a.method;if(a.do==='zero'){if(a.confirm!==true)result={ok:false};else {current.commandMethod='existing';current.bb.buttons={busy:true,status:'Sauvegarder…',backup:null};delete current.setup.bb;}} if(a.do==='rotaryLearn'){const ticket=current.rotary.capture.ticket+1;current.rotary.capture={ticket,armed:false,property:'InputStatus.JoystickPlugin.GT_Neo_B'+String(ticket).padStart(2,'0')};result.ticket=ticket;} if(a.do==='bbCheck')current.bb.page.rows=current.bb.page.rows.map(r=>r.id===a.id?{...r,on:a.on}:r); if(a.do==='setup'&&a.on)current.setup[a.key]={at:'maintenant',stale:false}; if(a.do==='displaySave')current.displays.config=a.config; if(a.do==='brightnessSave')current.brightness={adaptive:a.adaptive,fixedLevel:a.fixedLevel,minimum:a.minimum,current:100}; if(a.do==='displayLaunch')current.displays.tools.forEach(t=>{if(t.id===a.tool||a.tool==='all'&&current.displays.config.some(c=>c.Tool===t.id&&c.Monitor)){t.wanted=true;t.running=true;}}); if(a.do==='displayClose')current.displays.tools.forEach(t=>{if(t.id===a.tool||a.tool==='all'){t.wanted=false;t.running=false;}}); if(a.do==='rotarySave')current.rotary.config=a.config; if(a.do==='rotaryCancel')current.rotary.capture={ticket:current.rotary.capture.ticket,armed:false,property:null}; setTimeout(() => { res.writeHead(200, { 'content-type': 'application/json' }); res.end(JSON.stringify(result)); }, a.do === 'slow' ? 400 : 150); });
    return;
  }
  const file = url.pathname === '/' ? 'index.html' : url.pathname.slice(1);
  if (file === 'streamdeck-apercu.png' || file === 'streamdeck-apercu-xl.png') {
    const source = file === 'streamdeck-apercu.png' ? '../../streamdeck/apercu.png' : '../../streamdeck/apercu-xl.png';
    try { const data = readFileSync(new URL(source, root)); res.writeHead(200, { 'content-type': 'image/png' }); res.end(data); } catch { res.writeHead(404); res.end(); }
    return;
  }
  if(file.startsWith('fonts/')) { try {const data=readFileSync(new URL('../mur/'+file,root));res.writeHead(200,{'content-type':'font/woff2'});res.end(data);} catch {res.writeHead(404);res.end();} return; }
  try { const data = readFileSync(new URL(file, root)); res.writeHead(200, { 'content-type': file.endsWith('.html') ? 'text/html; charset=utf-8' : file.endsWith('.svg') ? 'image/svg+xml' : file.endsWith('.png') ? 'image/png' : 'image/jpeg' }); res.end(data); }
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
  const pages = ['home', 'commands', 'team', 'teamwall', 'settings', 'support', 'relais', 'profils', 'bb', 'deck', 'rotary', 'displays', 'mur', 'memo', 'equipe', 'site', 'diagnostic', 'guide', 'dev', 'souci', 'maj'];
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
  check(await page.locator('[data-pitcard]').count()===0 && await page.locator('#nav [data-go="collecte"]').count()===0,'pilote : pas de bloc collecte ni onglet développeur');
  check(!queries.at(-1)?.includes('pit=1'),'ouverture : pas de lecture des compteurs détaillés');
  // Setup: dash confirmed, deck steps « à refaire » (profile exported again since the import).
  check(await page.locator('#nav .nv').count()===4&&await page.textContent('h1')==='Mes affichages','navigation : quatre entrées, l’ancienne adresse de l’Accueil ouvre Mes affichages');
  const home = await page.textContent('#main');
  check(/À faire · \d/.test(home) && /réessaie les touches/.test(home) && !/Affichage placé/.test(home), 'à faire : les étapes qui restent, sans celles déjà confirmées');
  check(await page.locator('.todo-box [data-guide]').count()===1,'à faire : le guide peut reprendre');
  await page.waitForFunction(()=>document.querySelector('#main')?.textContent.includes('Essayer les boutons dans LMU, puis confirmer'));
  // The Stream Deck profile changed with an update: said in « À faire », gone once exported and imported.
  current.deckNew = true; current.setup.deckImported.stale = false;
  await page.reload(); await page.waitForFunction(()=>document.querySelector('.todo-box')?.textContent.includes('Nouveau profil Stream Deck'));
  if (photos) await page.screenshot({ path: `${photos}/accueil-nouveau-profil-stream-deck.png` });
  await page.locator('#main button[data-go="deck"]', { hasText: 'Voir' }).first().click(); await page.waitForSelector('[data-bb="bbDeckUpdate"]');
  current.deck.sizes[0].outdated = true;
  await page.waitForFunction(()=>/Nouveau profil disponible/.test(document.querySelector('#main').textContent));
  current.deckNew = false; current.deck.sizes[0].outdated = false;
  await page.goto(at('home')); await page.reload(); await page.waitForSelector('#main .page');
  check(!/profil Stream Deck/i.test(await page.textContent('#main')), 'à faire : rien sur le Stream Deck quand le profil est le même');
  const guide = current.guideFinished;
  current.setup.deckImported.stale = true; current.guideFinished = true;
  await page.reload(); await page.waitForSelector('#main .page');
  check(/Profil Stream Deck à importer/.test(await page.textContent('.todo-box')) && await page.locator('.todo-box .row').count()===1, 'à faire : profil exporté, import à confirmer, plus d’étapes une fois le guide fini');
  current.setup.deckImported.stale = false;
  await page.reload(); await page.waitForSelector('#main .page');
  check(await page.locator('.todo-box').count()===0,'à faire : rien d’affiché quand tout est fait');
  current.setup.deckImported.stale = true;
  current.guideFinished = guide;
  await page.reload(); await page.waitForSelector('#main .page');
  check(await page.locator('[data-setup="bb"][data-on="1"]').count()===0,'à faire : associations détectées sans confirmation automatique ni reconfiguration forcée');
  // Optional confirmation from the command page, no write to LMU.
  await page.goto(at('bb')); await page.waitForSelector('[data-setup="bb"][data-on="1"]');
  actions.length = 0;
  const done = page.locator('button[data-setup="bb"][data-on="1"]');
  await done.dblclick();
  await page.waitForTimeout(400);
  check(actions.filter((a) => a.do === 'setup' && a.key === 'bb').length === 1, 'double clic sur « C’est fait » : une seule action envoyée');

  await page.goto(at('home')); await page.waitForSelector('#main .page');
  // A reading that never comes back is dropped after its deadline, and the screen says so.
  hang = true;
  await page.waitForTimeout(6500);
  const offline = await page.evaluate(() => !!document.querySelector('#main .note[role=alert]'));
  check(offline, '/etat sans réponse : abandonnée après le délai, l’écran prévient (pas de gel)');
  hang = false;
  await page.waitForTimeout(2500);
  check(await page.evaluate(() => !document.querySelector('#main .note[role=alert]')), 'retour du plugin : l’avertissement disparaît');

  // Update notification is in the plugin DOM, dismissible, never forced during driving.
  current=state({update:'0.4.4',upd:{...state().upd,changes:[{type:'corrige',text:'Test'}]}});
  await page.goto(at('home'));
  await page.waitForSelector('#updateOverlay [data-later]');
  check(await page.locator('#updateOverlay [role="dialog"]').count()===1,'mise à jour : notification intégrée à la page');
  await page.click('#updateOverlay [data-later]');
  check(await page.locator('#updateOverlay [role="dialog"]').count()===0,'mise à jour : Plus tard masque le dialogue');
  current.game={state:'ok',title:'En piste',detail:''};
  await page.goto(at('home')); await page.waitForSelector('#main .page');
  check(await page.locator('#updateOverlay [role="dialog"]').count()===0,'mise à jour : aucun dialogue en piste');
  current=state();
  await page.goto(at('maj')); await page.click('[data-row-open="version"]');
  check(await page.locator('[data-channel]').count()===0 && await page.locator('[data-arm="rollback"]').count()===1,'mises à jour : aucun choix de canal, retour arrière conservé');
  // Commands: filters « À configurer » (TC+) and « Sans bouton associé » (TC+, ABS+).
  await page.goto(at('bb'));
  await page.waitForSelector('[data-bbfilter="todo"]');
  check(await page.locator('h1').textContent()==='Commandes'&&await page.locator('.section-tabs').count()===0&&await page.locator('[data-cmdrow]').count()===4&&await page.locator('[data-row="bb"] .display-editor').count()===1,'commandes : une page, quatre lignes, l’ancienne adresse ouvre la sienne');
  await page.click('[data-bbfilter="todo"]');
  let list = await page.textContent('#bblist');
  check(/TC/.test(list) && !/ABS/.test(list) && !/Carburant/.test(list), 'Commandes : filtre « À configurer »');
  await page.click('[data-bbfilter="nobutton"]');
  list = await page.textContent('#bblist');
  check(/TC/.test(list) && /ABS/.test(list) && !/Carburant/.test(list), 'Commandes : filtre « Sans bouton associé »');

  // A checkbox changes only the selection, never removes the command from the catalogue.
  await page.click('[data-bbrow$="|TC"]');
  await page.locator('[data-bbcheck="car.tc"]').uncheck();
  await page.waitForFunction(()=>document.querySelector('[data-bbcheck="car.tc"]')?.checked===false);
  check(await page.locator('[data-bbcheck="car.tc"]').count()===1,'commande décochée : reste visible même depuis un filtre');
  check(await page.locator('.set-row.off[data-bbrow$="|TC"]').count()===1,'commande décochée : grisée dans Toutes');
  await page.locator('[data-bbcheck="car.tc"]').check();
  await page.waitForFunction(()=>document.querySelector('[data-bbcheck="car.tc"]')?.checked===true);
  check(await page.locator('[data-bbcheck="car.tc"]').count()===1,'commande recochée : reste visible');
  await page.click('[data-bbfilter="all"]'); await page.fill('#bbq','Caméra suivante');
  await page.waitForSelector('[data-bbrow$="|Caméra"]');await page.click('[data-bbrow$="|Caméra"]');
  check(await page.locator('[data-bbcheck="cam.next"]').count()===1,'recherche : retrouve une commande non sélectionnée dans une autre famille');
  await page.fill('#bbq','');
  const online=current; current=state(); current.bb.page={...current.bb.page,lmu:{...current.bb.page.lmu,connected:false,controls:false,menu:false},prepare:{busy:false,summary:'Préparation arrêtée : An error occurred while sending the request.',log:[]},rows:rows.map(r=>({...r,buttons:r.id==='car.tc'?['B33']:r.buttons}))};
  await page.goto(at('bb')); await page.waitForSelector('[data-bbmore]'); await page.locator('[data-bbmore] summary').click();
  check(await page.locator('[data-bb="bbPrepare"]').isDisabled() && await page.locator('[data-bbfilter="todo"]').count()===0 && /LMU fermé/.test(await page.locator('.cmd-state').textContent()) && !/An error occurred/.test(await page.locator('#main').textContent()),'LMU fermé : aucune fausse préparation, aucun ancien message anglais');
  check(/B33/.test(await page.locator('#bblist').textContent()),'LMU fermé : association existante conservée');
  await page.click('[data-bbrow$="|TC"]');check(/LMU non vérifiable/.test(await page.locator('#bblist').textContent()),'LMU fermé : la ligne dit que la liaison n’est pas vérifiable');
  current=online; await page.goto(at('bb')); await page.waitForSelector('[data-bbmore]'); await page.locator('[data-bbmore] summary').click();
  check(await page.locator('[data-bb="bbPrepare"]').isDisabled(),'pas de préparation par défaut des fonctions sans bouton');
  await page.click('[data-bbscope="selected"]');check(await page.locator('[data-bb="bbPrepare"]').isEnabled(),'LMU lisible : préparation du catalogue explicitement choisie');
  // A new pilot makes a choice, not a destructive action. Old confirmed pilots bypass the choice.
  current=state({commandMethod:null}); actions.length=0;
  await page.goto(at('bb'));await page.waitForSelector('[data-command-start]');
  check(!actions.some(a=>a.do==='zero'||a.do==='bbPrepare'),'configuration initiale : aucune écriture automatique');
  await page.click('[data-command-choice="reset"]');await page.click('[data-command-continue]');await page.waitForSelector('[data-command-reset]');
  check(actions.some(a=>a.do==='commandMethod'&&a.method==='reset')&&!actions.some(a=>a.do==='zero'),'configuration initiale : choisir zéro ne supprime rien');
  await page.click('[data-command-reset]');await page.waitForSelector('[data-command-reset-cancel]');
  check(!actions.some(a=>a.do==='zero'),'configuration initiale : premier clic non destructif');
  await page.click('[data-command-reset-cancel]');
  await page.click('[data-command-reopen]');await page.click('[data-command-choice="keep"]');await page.click('[data-command-continue]');
  await page.waitForSelector('[data-command-prepare]');
  check(await page.locator('[data-command-prepare]').isEnabled(),'configuration initiale : préparer les liaisons sélectionnées après sauvegarde');
  await page.click('[data-command-prepare]');await page.waitForTimeout(300);
  check(actions.some(a=>a.do==='bbPrepare'&&a.id==='selected')&&!actions.some(a=>a.do==='zero'),'configuration initiale : garder appelle uniquement la préparation');
  current=state({commandMethod:null});current.setup.bb={at:'2026-12-01',stale:false};
  await page.goto(at('bb'));await page.waitForSelector('[data-command-reopen]');
  check(await page.locator('[data-command-start]').count()===0,'configuration initiale : ancien pilote confirmé non bloqué');
  await page.click('[data-command-reopen]');await page.click('[data-command-choice="reset"]');await page.click('[data-command-continue]');
  await page.waitForSelector('[data-command-reset]');await page.click('[data-command-reset]');await page.click('[data-command-reset]');await page.waitForTimeout(300);
  check(actions.filter(a=>a.do==='zero').length===1&&actions.some(a=>a.do==='zero'&&a.confirm===true),'configuration initiale : reset explicite après double confirmation');
  current=state({commandMethod:null});current.game={state:'idle',title:'Fermé',detail:''};current.bb.page.lmu.controls=false;
  await page.goto(at('bb'));await page.waitForSelector('[data-command-start]');await page.click('[data-command-later]');
  check(await page.locator('[data-command-start]').count()===0&&current.commandMethod===null,'configuration initiale : Plus tard ne valide aucun choix');
  await page.click('[data-command-reopen]');await page.click('[data-command-continue]');await page.waitForSelector('[data-command-prepare]');
  check(await page.locator('[data-command-prepare]').isDisabled(),'configuration initiale : préparation bloquée si LMU fermé');
  current=state();
  // Selected mirror directions can share a hidden seat dependency. Count it once; physical associations stay distinct.
  current=state();
  current.bb.page.rows=[
    {id:'Mirror.Left.Up',family:'Poste',group:'Rétroviseurs',label:'Rétro gauche haut',kind:3,on:true,ready:false,buttons:['Volant B12'],dependency:'Key.Seat.Up',seatLabel:'Siège haut',prepareAssociated:true},
    {id:'Mirror.Right.Up',family:'Poste',group:'Rétroviseurs',label:'Rétro droit haut',kind:3,on:true,ready:false,buttons:['Volant B13'],dependency:'Key.Seat.Up',seatLabel:'Siège haut',prepareAssociated:true}
  ];
  current.bb.page.comboStatus='Rétro gauche haut : impulsion envoyée ; effet à vérifier dans LMU.';
  await page.goto(at('bb'));await page.waitForSelector('[data-combo-status]');
  check((await page.locator('#bblist').textContent()).includes('Rétroviseur gauche')&&(await page.locator('#bblist').textContent()).includes('Rétroviseur droit')&&await page.locator('#bblist .pill.warn').count()===2,'rétros : regroupement et liaison manquante');
  check((await page.locator('[data-bb="bbPrepare"]').textContent()).includes('Relier 1 commande')&&await page.locator('[data-bb="bbPrepare"]').isEnabled(),'rétros : dépendance de siège partagée comptée une fois');
  check((await page.locator('[data-combo-status]').textContent()).includes('effet à vérifier'),'rétros : résultat final sans confirmation inventée');
  await page.click('[data-bbplug] summary');
  check((await page.locator('[data-bbplug]').textContent()).includes('EM - Mur pilote - Ouvrir/Fermer')&&(await page.locator('[data-bbplug]').textContent()).includes('EM - Profil 1'),'commandes : les boutons du plugin listés à un seul endroit');
  await page.click('[data-bbmore] summary');
  check(await page.locator('[data-bbmore] [data-bb="bbPrepare"]').count()===1&&await page.locator('#main details[data-resetopen]').count()===0,'commandes : un seul repli « Dépannage et outils »');
  if(photos){mkdirSync(photos,{recursive:true});await page.screenshot({path:photos+'/commandes-plugin-depannage.png',fullPage:true});}
  current=state();
  await page.goto(at('relais'));await page.waitForSelector('.dash-tile');
  check(await page.locator('.dash-tile').count()===3&&await page.locator('[data-dashfilter]').count()===0&&await page.locator('h1').textContent()==='Mes affichages','dashs : ancienne adresse, ligne ouverte dans Mes affichages');
  // A module that is off stays in the list, greyed, with its own switch (and nothing to open).
  current.modules.relais=false;
  await page.goto(at('displays'));await page.waitForSelector('[data-row="relais"]');
  check(await page.locator('[data-row="relais"].off [data-module="relais"]').count()===1&&await page.locator('[data-row="relais"] [data-row-open]').count()===0,'affichages : module coupé grisé, interrupteur sur sa ligne');
  current.modules.relais=true;
  await page.goto(at('maj'));await page.waitForSelector('#main .page');
  check(await page.locator('h1').textContent()==='Paramètres'&&await page.locator('.section-tabs').count()===0&&await page.locator('[data-module]').count()===1&&await page.locator('.display-editor').count()===0,'paramètres : une page sans onglets, lignes fermées');
  for(const [old,row] of [['diagnostic','diag'],['support','diag'],['souci','report'],['dev','dev']]){await page.goto(at(old));await page.waitForSelector('.display-editor');
    check(await page.locator('[data-row="'+row+'"] .display-editor').count()===1,'paramètres : ancienne adresse '+old+' sur sa ligne');}
  // A problem names itself on the closed row; the rest is folded.
  current.modules.mur=true;current.mur={...current.mur,running:false,status:'Port déjà pris'};
  await page.goto(at('maj'));await page.waitForSelector('[data-row="diag"] .pill.warn');
  check(/Mur des stands/.test(await page.textContent('[data-row="diag"]')),'diagnostic : le problème est nommé sans ouvrir');
  await page.click('[data-row-open="diag"]');
  check(/Port déjà pris/.test(await page.textContent('[data-row="diag"]'))&&await page.locator('[data-act="diagCopy"]').count()===1,'diagnostic : détail et copie dans la ligne');
  current=state();current.update='9.9.9';current.game={state:'ok',title:'En piste',detail:''};
  await page.goto(at('maj'));await page.waitForSelector('[data-row="version"] .display-editor');
  check(await page.locator('[data-row="version"] [data-act="update"]').isDisabled(),'version : une mise à jour ouvre sa ligne, bouton bloqué en piste');
  current=state();
  await page.goto(at('deck'));await page.waitForSelector('[data-bb="bbDeckUpdate"]');
  check(await page.locator('[data-row="deck"] .display-editor [data-module]').count()===0&&await page.locator('[data-row="deck"] h1').count()===0,'stream deck : sa ligne ouverte, sans interrupteur ni deuxième titre');
  // D2: Essentiel is selected by default (2 tabs: Stand, Garage); Complet shows 4 tabs (Stand, Garage, Caméra, Poste).
  check(await page.locator('[data-deck-pack="15:essentiel"]').getAttribute('aria-pressed')==='true' && await page.locator('[data-deck-preview="15"] .deck-tab').count()===2,'stream deck : pack Essentiel sélectionné par défaut avec 2 onglets');
  // Interactive preview: 15 keys, PIT selected by default, clicking Freins updates detail, Garage tab shows Profil 1.
  check(await page.locator('[data-deck-preview="15"] .deck-key').count()===15 && /PIT/.test(await page.textContent('[data-deck-detail="15"]')) && /EM - Voiture - Demande d'arrêt/.test(await page.textContent('[data-deck-detail="15"]')),'stream deck : aperçu 15 touches, PIT et son rôle affichés');
  await page.click('[data-deck-key="15:0:4,2"]');
  check(/Freins/.test(await page.textContent('[data-deck-detail="15"]')) && /EM - Stand - Freins changer ou garder/.test(await page.textContent('[data-deck-detail="15"]')),'stream deck : clic sur Freins affiche son effet et son rôle');
  await page.click('[data-deck-pack="15:complet"]');
  check(await page.locator('[data-deck-pack="15:complet"]').getAttribute('aria-pressed')==='true' && await page.locator('[data-deck-preview="15"] .deck-tab').count()===4,'stream deck : pack Complet affiche les 4 onglets d’aperçu');
  await page.click('[data-deck-page="15:1"]');
  check(/Profil 1/.test(await page.textContent('[data-deck-detail="15"]')) && /EM - Profil 1/.test(await page.textContent('[data-deck-detail="15"]')),'stream deck : onglet Garage affiche la page Garage');
  await page.click('[data-deck-pack="15:essentiel"]');
  await page.click('[data-deck-page="15:0"]');
  // The installed profile is updated in place; only the deck this PC has is shown, the other on request.
  check(await page.locator('[data-deck-size]').count()===1&&/mes 2 anciennes copies/.test(await page.textContent('#main')),'stream deck : seulement le modèle de ce PC, ses copies proposées au retrait');
  if (photos) await page.screenshot({ path: `${photos}/stream-deck.png` });
  check(await page.locator('[data-deck-wrong]').count()===0||!/Stream Deck/.test(await page.textContent('[data-deck-wrong]')),'stream deck : compatibilité repliée quand tout va');
  current.deck.appOk=false;await page.waitForFunction(()=>/Logiciel Stream Deck/.test(document.querySelector('[data-deck-wrong]')?.textContent||''));
  check(await page.locator('[data-deck-wrong]').isVisible(),'stream deck : version trop ancienne toujours visible');current.deck.appOk=true;
  await page.click('[data-bb="bbDeckUpdate"]');await page.waitForTimeout(300);
  let deckAct=actions.filter(a=>a.do==='bbDeckUpdate').at(-1);
  check(deckAct?.id==='15'&&deckAct.on===false&&deckAct.pack==='essentiel','stream deck : mise à jour sans toucher aux copies tant que ce n’est pas coché');
  await page.check('[data-deck-copies="15"]');await page.waitForTimeout(4300);
  check(await page.locator('[data-deck-copies="15"]').isChecked(),'stream deck : le choix reste coché après une lecture');
  await page.click('[data-bb="bbDeckUpdate"]');await page.waitForTimeout(300);
  deckAct=actions.filter(a=>a.do==='bbDeckUpdate').at(-1);
  check(deckAct?.on===true,'stream deck : copies retirées si le pilote le demande');
  await page.click('[data-deck-all]');await page.waitForSelector('[data-deck-size="32"] [data-bb="bbDeck"]');
  await page.click('[data-deck-size="32"] [data-deck-pack="32:complet"]');
  await page.click('[data-deck-size="32"] [data-bb="bbDeck"]');await page.waitForTimeout(300);
  let deckInstallAct=actions.filter(a=>a.do==='bbDeck').at(-1);
  check(deckInstallAct?.id==='32'&&deckInstallAct?.pack==='complet','stream deck : version 32 touches Complet installable');
  Object.assign(current.deck.sizes[1],{installed:true,present:true,pack:'complet',menus:[{id:'AAA',name:'Bureau'},{id:'BBB',name:'Stream'}],menu:'AAA'});
  await page.waitForSelector('[data-deck-menu="32"]');await page.selectOption('[data-deck-menu="32"]','BBB');
  if (photos) await page.screenshot({ path: `${photos}/stream-deck-xl.png` });
  await page.click('[data-deck-size="32"] [data-bb="bbDeckUpdate"]');await page.waitForTimeout(300);
  check(actions.filter(a=>a.do==='bbDeckUpdate').at(-1)?.menu==='BBB','stream deck : la touche Accueil ouvre le profil choisi');
  // D6: export individual .shsdb keys for Mini / Neo / Plus.
  check(await page.locator('[data-bb="bbDeckKeys"]').isVisible(),'stream deck : bouton export touches .shsdb visible');
  await page.click('[data-bb="bbDeckKeys"]');await page.waitForTimeout(200);
  check(actions.filter(a=>a.do==='bbDeckKeys').length===1,'stream deck : clic sur Exporter les touches (.shsdb) envoie bbDeckKeys');
  await page.click('[data-cmdrow="deck"]');
  check(await page.locator('.display-editor').count()===0&&await page.locator('[data-row="deck"] .pill.warn').textContent()==='À installer','commandes : une ligne se referme, son état reste visible');
  // Profiles: one table, renamed and applied from it, the next stop's lines on demand.
  current.profiles.slots[0].pit=[{key:'TIRES',k:'Pneus',v:'Medium',on:true},{key:'WING',k:'Aileron',v:'P10',on:false}];
  current.profiles.slots[1].drive=[{k:'TC',v:'7'},{k:'ABS',v:'4'}];
  await page.click('[data-cmdrow="profils"]');await page.waitForSelector('.prof-table .diff');
  check(await page.locator('.prof-table .diff').allTextContents().then(v=>v.join())==='7'&&await page.locator('[data-rename]').count()===3&&await page.locator('[data-apply="2"]').isDisabled(),'profils : tableau, seule la valeur différente est colorée, un profil vide ne s’applique pas');
  await page.click('[data-profpit="0"]');
  check(await page.locator('.prof-pit [data-pit="0"]').count()===2,'profils : lignes du prochain arrêt sur demande');
  // Narrow window: nothing sticks out of an open row.
  await page.setViewportSize({width:390,height:844});
  for(const id of ['profils','rotary','deck','bb']){await page.goto(at(id));await page.waitForSelector('.cmd-in');await page.waitForTimeout(150);
    const out=await page.evaluate(()=>{const m=document.querySelector('.cmd-in'),x=m.getBoundingClientRect().right;return [...m.querySelectorAll('*')].filter(e=>e.getBoundingClientRect().right>x+1).length;});
    check(out===0,'commandes : '+id+' tient à 390 px');}
  await page.setViewportSize({width:1280,height:820});
  // Two sides of one setting on one line; the module off leaves its switch.
  current.bb.page.rows=[{id:'k1',family:'Voiture',group:'Électronique',label:'TC précédent',kind:1,ready:true,on:true,buttons:['GT Neo bouton 34'],role:'a'},{id:'k2',family:'Voiture',group:'Électronique',label:'TC suivant',kind:1,ready:true,on:true,buttons:['GT Neo bouton 33'],role:'b'}];
  await page.goto(at('bb'));await page.waitForSelector('[data-bbrow]');
  check(await page.locator('[data-bbrow]').count()===1&&/TC\s*− bouton 34\s*\+ bouton 33/.test(await page.locator('[data-bbrow]').innerText()),'commandes : − et + sur la même ligne');
  await page.click('[data-bbrow]');check(await page.locator('[data-bbtest]').count()===2,'commandes : la ligne ouverte garde les deux « Tester »');
  current.bb.page.mapper={ready:false,roles:0,status:'Coupé'};
  await page.goto(at('commands'));await page.waitForSelector('[data-row="bb"] .pill.warn');
  check(await page.locator('[data-row="bb"] .pill.warn').textContent()==='Control Mapper à relier'&&await page.locator('.display-editor').count()===0,'commandes : un problème se voit sans rien ouvrir');
  current=state();
  await page.goto(at('team'));await page.waitForSelector('[data-module="equipe"]');
  check(await page.locator('h1').textContent()==='Mon équipe'&&await page.locator('[data-row]').count()===3&&await page.locator('[data-driving]').count()===0&&queries.some(q=>q.includes('team=1')),'mon équipe : trois lignes, personne en piste');
  current.site={...current.site,linked:true,state:'ok',title:'Connecté'};current.driving=[{name:'Leo <b>',track:'Spa',car:'Ferrari 499P'}];current.sync={...current.sync,waiting:2};
  await page.goto(at('team'));await page.waitForSelector('[data-driving]');
  check(await page.locator('[data-driving] [data-site="/mur.html"]').count()===1&&/Leo <b>/.test(await page.textContent('[data-driving]')),'mon équipe : le coéquipier en piste, vers le mur');
  check(await page.locator('[data-act="paste"]').count()===0&&/2 en attente/.test(await page.textContent('[data-row="memo"]')),'mon équipe : relié, pas de gros bouton ; envoi en attente visible');
  current.site={...current.site,linked:false,state:'idle',title:'Pas relié'};
  await page.goto(at('team'));await page.waitForSelector('[data-row="account"] .btn.p[data-act="paste"]');
  check(await page.locator('[data-driving]').count()===0,'mon équipe : sans compte, la ligne s’ouvre sur « Coller mon code »');
  current=state();
  await page.goto(at('teamwall'));await page.waitForSelector('[data-row="equipe"] [data-site="/mur.html"]');
  check(await page.locator('h1').textContent()==='Mon équipe','mur équipage : ancienne adresse vers Mon équipe');
  // Rotary: direct editing, explicit confirmation for individual capture, automatic multi-position capture.
  await page.goto(at('rotary'));await page.waitForSelector('[data-rot-add]');
  await page.click('[data-rot-add]');
  await page.selectOption('[data-rot-size="0"]','2');
  check(await page.locator('[data-rot-field="Label"]').count()===2 && !await page.locator('[data-rot-field="Input"]').first().isVisible(),'rotary : toutes les positions éditables, propriétés repliées');
  await page.fill('[data-rot-field="Label"][data-r="0"][data-p="0"]','Volume radio');
  await page.click('[data-rot-learn="0:0"]');await page.waitForSelector('[data-rot-use]',{timeout:5000});await page.click('[data-rot-use]');
  await page.click('[data-rot-save]');await page.waitForTimeout(500);
  let rotarySave=actions.filter(a=>a.do==='rotarySave').at(-1);
  check(rotarySave?.config.length===1&&rotarySave.config[0].Positions.length===2&&rotarySave.config[0].Positions[0].Label==='Volume radio'&&rotarySave.config[0].Positions[0].Input==='InputStatus.JoystickPlugin.GT_Neo_B01','rotary : association individuelle enregistrée');
  await page.click('[data-rot-all="0"]');
  await page.waitForFunction(()=>!UI.rotGroup&&UI.rotDraft?.[0]?.Positions?.[1]?.Input==='InputStatus.JoystickPlugin.GT_Neo_B03',null,{timeout:12000});
  await page.click('[data-rot-save]');await page.waitForTimeout(500);
  rotarySave=actions.filter(a=>a.do==='rotarySave').at(-1);
  check(rotarySave.config[0].Positions.map(p=>p.Input).join(',')==='InputStatus.JoystickPlugin.GT_Neo_B02,InputStatus.JoystickPlugin.GT_Neo_B03','rotary : apprentissage groupé, deux entrées distinctes');
  await page.click('[data-rot-add]');await page.click('[data-rot-add]');await page.click('[data-rot-add]');
  check(await page.locator('[data-rot-open]').count()===4&&await page.locator('[data-rot-add]').isDisabled(),'rotary : quatre sélecteurs maximum');
  await page.click('[data-rot-remove="3"]');await page.click('[data-rot-remove-confirm]');
  check(await page.locator('[data-rot-open]').count()===3,'rotary : suppression individuelle');
  await page.click('[data-rot-cancel]');current.rotary.config=[];
  // Display Manager: save a wall assignment and launch/close all via explicit actions.
  await page.goto(at('displays'));
  await page.waitForSelector('[data-display-picker]');
  check(await page.locator('[data-display-field="Monitor"]').count()===0,'affichages : aucun éditeur inutile avant ajout');
  check(await page.locator('[data-row="mur"]').count()===1&&await page.locator('[data-display="wall"]').count()===0&&await page.locator('.display-screen').count()===2,'affichages : le mur sur une seule ligne, plan des deux écrans');
  {const box=await page.locator('[data-screen="DISPLAY2"]').boundingBox();
   await page.mouse.move(box.x+box.width/2,box.y+box.height/2);await page.mouse.down();await page.mouse.move(box.x+box.width/2,box.y+box.height/2+40,{steps:5});await page.mouse.up();await page.waitForTimeout(300);
   const moved=actions.filter(a=>a.do==='displayLayout').at(-1);
   check(moved?.layout?.DISPLAY2?.y>0&&moved.layout.DISPLAY1?.x===0,'affichages : un écran du plan se déplace et s’enregistre');
   // The same small move back to its snapped place, then an interrupted drag: the plan always shows the saved place.
   const placed=()=>page.locator('[data-screen="DISPLAY2"]').evaluate(e=>[e.style.left,e.style.top].join());
   const before=await placed(), at=await page.locator('[data-screen="DISPLAY2"]').boundingBox(), cx=at.x+at.width/2, cy=at.y+at.height/2;
   await page.mouse.move(cx,cy);await page.mouse.down();await page.mouse.move(cx+1,cy,{steps:2});await page.mouse.up();await page.waitForTimeout(200);
   check(await placed()===before,'affichages : un écran aimanté revient à sa place');
   const sent=actions.filter(a=>a.do==='displayLayout').length;
   await page.mouse.move(cx,cy);await page.mouse.down();await page.mouse.move(cx+60,cy+30,{steps:3});
   await page.evaluate(()=>document.dispatchEvent(new PointerEvent('pointercancel',{bubbles:true})));await page.mouse.up();await page.waitForTimeout(200);
   check(await placed()===before&&actions.filter(a=>a.do==='displayLayout').length===sent,'affichages : un glissement interrompu ne bouge ni n’enregistre rien');}
  await page.click('[data-display-picker]');
  check(await page.locator('[data-display-add="wall"]').count()===0,'affichages : le mur ne s’ajoute pas une deuxième fois');
  await page.click('[data-display-picker]');
  await page.click('[data-row-open="mur"]');
  await page.waitForSelector('[data-display-field="Monitor"][data-tool="wall"]');
  check(await page.locator('[data-row="mur"] svg.qr').count()===1,'affichages : écran du PC et tablette dans la ligne du mur');
  await page.selectOption('[data-display-field="Monitor"][data-tool="wall"]','DISPLAY2');
  await page.selectOption('[data-display-field="LaunchMode"][data-tool="wall"]','track');
  check(await page.locator('[data-display-picker]').isDisabled(),'affichages : un seul éditeur non enregistré à la fois');
  await page.click('[data-display-save]');
  await page.waitForTimeout(500);
  await page.click('[data-display-picker]');
  await page.click('[data-display-add="rotary"]');
  await page.selectOption('[data-display-field="Monitor"][data-tool="rotary"]','DISPLAY1');
  await page.selectOption('[data-display-field="Corner"][data-tool="rotary"]','free');
  await page.locator('[data-display-field="X"][data-tool="rotary"]').fill('35');
  await page.locator('[data-display-field="Y"][data-tool="rotary"]').fill('70');
  await page.locator('[data-display-field="Scale"][data-tool="rotary"]').fill('125');
  await page.click('[data-display-preview="rotary"]');
  await page.waitForTimeout(500);
  const preview=actions.filter(a=>a.do==='displayPreview').at(-1);
  check(preview?.assignment.X===35&&preview.assignment.Y===70&&preview.assignment.Scale===125,'écrans : aperçu libre avant enregistrement');
  check(await page.locator('.display-editor [data-display-save]').count()===1,'affichages : actions dans l’éditeur');
  check(await page.locator('[data-display-extra]').count()===0,'affichages : aucun doublon de modules');
  const layout=await page.locator('.display-fields').evaluate(e=>({cols:getComputedStyle(e).gridTemplateColumns.split(' ').length,main:document.querySelector('main').scrollHeight-document.querySelector('main').clientHeight}));
  check(layout.cols===2,'affichages : deux colonnes à 1280 px');
  if(photos){mkdirSync(photos,{recursive:true});await page.screenshot({path:photos+'/affichages-configuration-1280.png'});}
  await page.click('[data-display-save]');
  await page.waitForTimeout(500);
  const displaySave=actions.filter(a=>a.do==='displaySave').at(-1);
  check(displaySave?.config.some(a=>a.Tool==='wall'&&a.Monitor==='DISPLAY2'&&a.AutoTrack&&!a.Auto),'écrans : affectation et lancement en piste enregistrés');
  check(displaySave?.config.some(a=>a.Tool==='rotary'&&a.Corner==='free'&&a.X===35&&a.Y===70&&a.Scale===125),'écrans : position libre et taille enregistrées');
  check(await page.locator('[data-display-field="Monitor"]').count()===0,'affichages : détails repliés après sauvegarde');
  // Brightness: a row of the list, saved as soon as it changes (no page over the others).
  await page.click('[data-row-open="light"]');
  check(await page.locator('#brightness-mode option').count()===2&&await page.locator('h1').textContent()==='Mes affichages','luminosité : deux modes, dans la liste');
  await page.selectOption('#brightness-mode','adaptive');
  await page.waitForTimeout(400);
  check(actions.some(a=>a.do==='brightnessSave'&&a.adaptive===true),'luminosité : mode enregistré tout de suite');
  await page.fill('#brightness-min','55');await page.locator('#brightness-min').press('Tab');
  await page.waitForTimeout(400);
  check(actions.some(a=>a.do==='brightnessSave'&&a.adaptive===true&&a.minimum===55),'luminosité : minimum enregistré tout de suite');
  await page.click('[data-row-open="light"]');
  await page.goto(at('displays'));
  await page.waitForSelector('[data-display-launch="all"]');
  await page.click('[data-display-launch="all"]');
  await page.waitForTimeout(500);
  await page.click('[data-display-close="all"]');
  await page.waitForTimeout(500);
  check(actions.some(a=>a.do==='displayLaunch'&&a.tool==='all')&&actions.some(a=>a.do==='displayClose'&&a.tool==='all'),'écrans : lancement et fermeture groupés');
  await page.goto(at('displays'));
  await page.waitForSelector('.display-screen .display-tag');
  check((await page.locator('.display-screen.used').allTextContents()).some(t=>t.startsWith('Écran 2')&&t.includes('Mur des stands')),'affichages : le plan montre le mur sur son écran');
  await page.click('[data-row-open="mur"]');
  await page.click('[data-display-remove="wall"]');
  check(await page.locator('.display-editor [data-display-save]').textContent()==='Confirmer le retrait','affichages : retrait confirmé dans la ligne');
  await page.click('[data-display-cancel]');
  check(await page.locator('[data-display-remove="wall"]').count()===1,'affichages : annulation du retrait');
  await page.click('[data-display-remove="wall"]');
  await page.click('[data-display-save]');
  await page.waitForTimeout(500);
  check(!actions.filter(a=>a.do==='displaySave').at(-1).config.some(a=>a.Tool==='wall'),'écrans : retrait confirmé, autres affectations conservées');
  // Mur: the QR code says the network address with its key.
  await page.goto(at('mur'));
  await page.waitForSelector('svg.qr');
  check(await page.locator('h1').textContent()==='Mes affichages'&&await page.locator('[data-row="mur"] [data-module="mur"]').count()===1,'mur : ancienne adresse, ligne du mur ouverte avec son interrupteur');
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

  // PUBLIC never offers development tools, even from Assistance.
  current=state({developerBuild:false,perf:null});
  await page.goto(at('diagnostic'));await page.waitForSelector('#main .page');
  check(await page.locator('[data-go="benchmark"], [data-row="tools"], [data-go="collecte"]').count()===0,'PUBLIC : aucun outil de développement');
  // DEV guided flow is available without the developer switch.
  current=state({developerBuild:true,perf:null,pitEnabled:true,pitTodo:1,pitProgress:{target:10,layouts:[{track:'Le Mans',length:13626,entries:3,exits:10,exitMeasured:true,rawEntries:3,rawExits:10}]},pitReferences:[]});
   await page.goto(at('collecte'));await page.waitForFunction(()=>document.querySelector('#main')?.textContent.includes('À faire'));
   check(await page.locator('#main').textContent().then(x=>x.includes('Il manque 7 entrées')&&!x.includes('PROCHAINE ÉTAPE')),'collecte : ce qui manque, rien à faire');
   check(queries.some(q=>q.includes('pit=1')),'collecte : état dédié demandé');
 current.pitProgress.layouts=[{track:'Spa',length:6982,fingerprint:'v2:'+'a'.repeat(64),at:'2026-12-11T11:00:00.123Z',entries:10,exits:10,entryMeasured:true,exitMeasured:true,rawEntries:10,rawExits:10,ready:true,entryAdjustment:0,exitAdjustment:0}];
 await page.goto(at('collecte'));await page.waitForFunction(()=>document.querySelector('#main')?.textContent.includes('Contrôler Spa'));
 check(await page.locator('#nav [data-go="collecte"] .nv-count').textContent()==='1','collecte : chiffre des choses à faire sur l’onglet');
 await page.locator('[data-pit-open]').first().click();await page.waitForSelector('[data-pit-review="adjust"]');
 const minus=page.locator('[data-pit-review="adjust"][data-direction="entry"][data-delta="-1"]');
 const plusExit=page.locator('[data-pit-review="adjust"][data-direction="exit"][data-delta="1"]');
 await minus.click();await page.waitForFunction(()=>document.querySelector('[data-pit-review="adjust"][data-direction="entry"][data-delta="-1"]')?.nextElementSibling?.textContent==='-1 m');
 await minus.click();await page.waitForFunction(()=>document.querySelector('[data-pit-review="adjust"][data-direction="entry"][data-delta="-1"]')?.nextElementSibling?.textContent==='-2 m');
 await plusExit.click();await page.waitForFunction(()=>document.querySelector('[data-pit-review="adjust"][data-direction="exit"][data-delta="-1"]')?.nextElementSibling?.textContent==='+1 m');
 check(current.pitProgress.layouts[0].entryAdjustment===-2&&current.pitProgress.layouts[0].exitAdjustment===1,'collecte : clics successifs et deux corrections indépendantes');
 await page.locator('[data-pit-adjust-input="entry"]').fill('-250');await page.locator('[data-pit-review="setAdjust"][data-direction="entry"]').click();
 await page.waitForFunction(()=>document.querySelector('[data-pit-review="adjust"][data-direction="entry"][data-delta="-1"]')?.nextElementSibling?.textContent==='-250 m');
 await minus.click();await page.waitForFunction(()=>document.querySelector('[data-pit-review="adjust"][data-direction="entry"][data-delta="-1"]')?.nextElementSibling?.textContent==='-251 m');
 await page.locator('[data-pit-adjust-input="exit"]').fill('300');await page.locator('[data-pit-review="setAdjust"][data-direction="exit"]').click();
 await page.waitForFunction(()=>document.querySelector('[data-pit-review="adjust"][data-direction="exit"][data-delta="-1"]')?.nextElementSibling?.textContent==='+300 m');
 check(current.pitProgress.layouts[0].entryAdjustment===-251&&current.pitProgress.layouts[0].exitAdjustment===300,'collecte : saisie directe de plusieurs centaines de mètres et pas de plafond fixe');
 await page.locator('[data-pit-review="resetAdjust"]').click();await page.waitForFunction(()=>document.querySelector('[data-pit-review="adjust"][data-direction="entry"][data-delta="-1"]')?.nextElementSibling?.textContent==='0 m'&&document.querySelector('[data-pit-review="adjust"][data-direction="exit"][data-delta="-1"]')?.nextElementSibling?.textContent==='0 m');
 check(current.pitProgress.layouts[0].entryAdjustment===0&&current.pitProgress.layouts[0].exitAdjustment===0,'collecte : remise à zéro confirmée');
 await page.locator('[data-pit-review="open"]').click();
 await page.locator('[data-pit-review-check="0"]').check();await page.locator('[data-pit-review-check="1"]').check();
 await page.locator('[data-pit-review="approve"]').click();
 await page.waitForFunction(()=>document.querySelector('[data-pit-done]')?.textContent.includes('1'));
 await page.click('[data-pit-done]');
 await page.waitForFunction(()=>document.querySelector('#main').textContent.includes('En production. Les pilotes le reçoivent'));
 check(actions.some(a=>a.do==='pitReviewApprove'&&a.origin==='https://endurance-manager.app'&&a.checks.every(Boolean)),'collecte : validation et publication explicites sur le site lié');
  current.pitProgress.layouts=[{track:'Spa',length:6982,fingerprint:'v2:'+'b'.repeat(64),entries:10,exits:10,ready:true,validated:true,reviewed:true},{track:'Monza',length:5781,fingerprint:'v2:'+'c'.repeat(64),entries:10,exits:10,ready:true,reviewed:true,publications:{'https://endurance-manager.app':{revision:4}}}];
  await page.goto(at('collecte'));await page.waitForSelector('[data-pit-done]');
  check((await page.locator('[data-pit-done]').textContent()).includes('Partagés')&&(await page.locator('[data-pit-done]').textContent()).includes('2'),'collecte : partagés repliés avec compteur');
  await page.click('[data-pit-done]');
  check((await page.locator('#main').textContent()).includes('↻'),'collecte : envoyé, sur ton mur au prochain démarrage');
  current.pitPilots={total:2,revisions:{'3':1,'4':1}};
  current.pitProgress.layouts.push({track:'Imola',length:4901,fingerprint:'v2:'+'d'.repeat(64),entries:10,exits:10,ready:true,validated:true,reviewed:true,publications:{'https://endurance-manager.app':{revision:4}}});
  current.pitProgress.layouts[0].publications={'https://endurance-manager.app':{revision:3}};
  await page.goto(at('collecte'));await page.waitForSelector('[data-pit-done]');
  await page.click('[data-pit-done]');
  check((await page.locator('#main').textContent()).includes('1/2 pilotes')&&(await page.locator('#main').textContent()).includes('2/2 pilotes'),'collecte : pilotes qui ont reçu chaque circuit');
  current.pitReferences=[
    {id:'spa.wec',circuit:'Spa-Francorchamps',layout:'Grand Prix / WEC',pack:'Jeu de base',pitGroup:'spa.wec',primary:true,pitLabel:'Stands WEC / GP'},
    {id:'spa.elms',circuit:'Spa-Francorchamps',layout:'ELMS',pack:'Jeu de base',pitGroup:'spa.wec',primary:false,pitLabel:null},
    {id:'spa.endurance',circuit:'Spa-Francorchamps',layout:'Endurance',pack:'Jeu de base',pitGroup:'spa.endurance',primary:true,pitLabel:'Stands Endurance'},
    {id:'silverstone.wec',circuit:'Silverstone',layout:'Grand Prix WEC — Wing',pack:'ELMS Pack 1',pitGroup:'silverstone.wec',primary:true,pitLabel:'Stands Wing'},
    {id:'silverstone.national',circuit:'Silverstone',layout:'National',pack:'ELMS Pack 1',pitGroup:'silverstone.national',primary:true,pitLabel:'Stands National'}
  ];
  current.pitProgress.layouts=[{track:'Spa-Francorchamps',length:7004,fingerprint:'v2:'+'e'.repeat(64),entries:10,exits:10,ready:true,validated:true,reviewed:true}];
  await page.goto(at('collecte'));await page.waitForSelector('[data-pit-done]');
  const refText=await page.locator('#main').textContent();
  check(refText.includes('1 / 4 voies partagées')&&refText.includes('Stands Endurance')&&refText.includes('Stands National'),'collecte : voies principales et stands différents (Spa et Silverstone)');
  await page.click('[data-pit-done]');
  await page.locator('[data-pit-vars]').first().click();
  check((await page.locator('#main').textContent()).includes('Mêmes stands')&&(await page.locator('#main').textContent()).includes('ELMS'),'collecte : variantes mêmes stands dépliables sous la voie principale');
  current.pitReferences=[];
  await page.goto(at('diagnostic'));await page.waitForSelector('[data-go="benchmark"]');
  await page.click('[data-go="benchmark"]');await page.waitForSelector('[data-benchscenario]');
  await page.selectOption('[data-benchscenario]','D');
  check(await page.locator('#main').textContent().then(x=>x.includes('Ouvre le mur pilote')&&x.includes('5 min')),'test guidé : sélection et consignes');
  actions.length=0;await page.click('[data-benchstart]');await page.waitForTimeout(300);
  check(actions.some(a=>a.do==='perfGuideStart'&&a.scenario==='D'),'test guidé : lancement avec identifiant de scénario');
  current.benchmark={...current.benchmark,phase:'running',scenario:'D',name:'Mur des stands',remaining:123,target:300};
  await page.waitForSelector('[data-benchstop]');
  check(await page.locator('#main').textContent().then(x=>x.includes('2:03')),'test guidé : compte à rebours serveur');
  actions.length=0;await page.click('[data-benchstop]');await page.waitForTimeout(300);
  check(actions.some(a=>a.do==='perfGuideStop'),'test guidé : arrêt anticipé');
  const result={id:'test-D',scenario:'D',name:'Mur des stands',version:'0.4.4',date:'2026-12-03',seconds:177,target:300,early:true};
  current.benchmark={...current.benchmark,phase:'done',latest:result,history:[result]};
  await page.waitForSelector('[data-benchopen]');actions.length=0;await page.locator('[data-benchopen]').first().click();await page.click('[data-benchall]');await page.waitForTimeout(300);
  check(actions.some(a=>a.do==='perfGuideOpen'&&a.id==='test-D')&&actions.some(a=>a.do==='perfGuideAll'),'test guidé : récupération individuelle et groupée');
  current=state();
  current=state({developerBuild:true});
  // Mesure avancée: six folded parts that never overflow, opened all at once at 860 px.
  for (const width of [1280, 860]) {
    await page.setViewportSize({ width, height: 820 });
    await page.goto(at('diagnostic'));
    await page.waitForSelector('[data-row-open="tools"]');
    check(await page.locator('[data-perfopen]').count()===0,'assistance : benchmark masqué par défaut');
    await page.click('[data-row-open="tools"]');
    await page.waitForSelector('[data-perfopen]', {state:'attached'});
    check(await page.locator('#nav [data-go="collecte"]').count()===1,'DEV : onglet collecte restauré');
    await page.locator('[data-perfopen] > summary').click();
    await page.waitForSelector('[data-perfsection="6. Stabilité"]', {state:'attached'});
    await page.evaluate(() => document.querySelectorAll('[data-perfopen] details').forEach(d => { d.open=true; }));
    await page.waitForTimeout(200);
    const perf = await page.evaluate(() => { const m = document.querySelector('main'); const t = document.querySelector('[data-perfopen]').textContent; return { wide: m.scrollWidth - m.clientWidth, t }; });
    check(perf.wide <= 1 && ['1. Résumé', '2. CPU et mémoire', '3. Télémétrie', '4. Interface', '5. Réseau', '6. Stabilité'].every((x) => perf.t.includes(x)) && /WebView2 de SimHub/.test(perf.t) && /Fil de lecture du plugin/.test(perf.t),
      `mesure avancée à ${width} px : six parties, SimHub / WebView2 / plugin séparés${perf.wide > 1 ? ', déborde de ' + perf.wide + ' px' : ''}`);
  }
  await page.setViewportSize({ width: 1280, height: 820 });
  // While it measures, the page says which page it is and how long it took to draw (ui=); never when it does not.
  queries.length = 0;
  current={...current,perf:{...current.perf,seconds:current.perf.seconds+1}};
  await page.waitForTimeout(3500);
  check(queries.some((q) => /[?&]p=maj/.test(q) && /[?&]ui=r%3A\d/.test(q)), 'mesure allumée : page et temps de rendu envoyés avec /etat');
  current = state({ perf: null });
  await page.goto(at('home'));
  await page.waitForSelector('#main .page');
  queries.length = 0;
  await page.waitForTimeout(3500);
  check(queries.length > 0 && queries.every((q) => !/ui=|[?&]p=/.test(q)), 'mesure coupée : /etat sans rien de plus');
  // A hidden page asks nothing; it reads again when it shows.
  await page.evaluate(() => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => true }); document.dispatchEvent(new Event('visibilitychange')); });
  await page.waitForTimeout(500);
  queries.length = 0;
  await page.waitForTimeout(4000);
  const hiddenAsked = queries.length;
  await page.evaluate(() => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => false }); document.dispatchEvent(new Event('visibilitychange')); });
  await page.waitForTimeout(3500);
  check(hiddenAsked === 0 && queries.length > 0, `page masquée : aucune lecture (${hiddenAsked}), reprise quand elle revient`);
  // A stopped measure: export CSV / JSON, copy, reset after confirmation.
  current = state({ developerBuild:true, perf: Object.assign({}, state().perf, { on: false, stoppedAt: '2026-11-28 21:21:00' }) });
  await page.goto(at('diagnostic'));
  await page.waitForSelector('[data-row-open="tools"]');
    check(await page.locator('[data-perfopen]').count()===0,'assistance : benchmark masqué par défaut');
    await page.click('[data-row-open="tools"]');
    await page.waitForSelector('[data-perfopen]', {state:'attached'});
  await page.locator('[data-perfopen] > summary').click();
  await page.waitForSelector('[data-perfsection="6. Stabilité"]', {state:'attached'});
  actions.length = 0;
  await page.click('[data-perfexport="csv"]'); await page.click('[data-perfexport="json"]');
  await page.click('[data-arm="perfReset"]');
  await page.waitForTimeout(400);
  check(actions.some((x) => x.do === 'perfExport' && x.format === 'csv') && actions.some((x) => x.do === 'perfExport' && x.format === 'json') && !actions.some((x) => x.do === 'perfReset'), 'mesure arrêtée : export CSV et JSON, réinitialisation pas sans confirmation');
  current = state();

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