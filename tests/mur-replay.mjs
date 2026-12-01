// Laboratoire du vrai mur : export de Replay, pas de SimHub ni de site ni de données inventées.
// NODE_PATH=... node tests/mur-replay.mjs <mur-replay.json> <dossier-resultats> [--show]
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { performance } from 'node:perf_hooks';
import { join } from 'node:path';
import assert from 'node:assert/strict';
const { chromium } = createRequire(import.meta.url)('playwright');
const [file, out] = process.argv.slice(2);
assert.ok(file && out, 'mur-replay.mjs <mur-replay.json> <dossier-resultats> [--show]');
const data = JSON.parse(readFileSync(file, 'utf8'));
assert.equal(data.version, 1);
assert.ok(['fixture-reconstituee','enregistrement-emrec'].includes(data.source));
const frames = data.frames;
assert.ok(Array.isArray(frames) && frames.length >= 2 && frames.length <= 1200);
assert.equal(frames[0].at, 0);
assert.equal(frames[0].view?.vue?.Live, true);
assert.ok(frames.every((f,i)=>Number.isFinite(f.at) && f.at >= 0 && (i === 0 || f.at >= frames[i-1].at)));
const duration = frames.at(-1).at;
assert.ok(duration >= 4000 && duration <= 60001, 'Extrait trop court ou trop long');
assert.ok(frames.some(f=>Number.isFinite(f.traffic?.et) && f.traffic.length > 0), 'Aucun trafic enregistré');
mkdirSync(out, {recursive:true});
const root = new URL('../src/mur/', import.meta.url);
const browser = await chromium.launch({headless:!process.argv.includes('--show')});
try {
  const page = await browser.newPage({viewport:{width:1920,height:1080}});
  const errors = [], requests = {vue:[],traffic:[]};
  let origin = null, index = 0, view = frames[0].view;
  function advance() {
    const elapsed = origin === null ? 0 : performance.now()-origin;
    while (index+1 < frames.length && frames[index+1].at <= elapsed) {
      index++; if (frames[index].view) view = frames[index].view;
    }
  }
  page.on('pageerror',e=>errors.push(String(e)));
  await page.route('**/*',async route=>{
    const url = new URL(route.request().url());
    if (url.origin !== 'http://mur.test') return route.abort();
    const p = url.pathname;
    if (p === '/vue' || p === '/traffic') {
      advance();
      if(origin !== null) requests[p.slice(1)].push(performance.now()-origin);
      return route.fulfill({json:p === '/vue' ? view : frames[index].traffic});
    }
    if(p === '/place') return route.fulfill({body:'OK'});
    const name = p === '/' ? 'index.html' : p.slice(1);
    if(!/^[a-zA-Z0-9._/-]+$/.test(name) || name.includes('..')) return route.fulfill({status:404});
    try {
      return route.fulfill({body:readFileSync(new URL(name,root)),contentType:name.endsWith('.html')?'text/html; charset=utf-8':name.endsWith('.css')?'text/css':name.endsWith('.woff2')?'font/woff2':'application/octet-stream'});
    } catch { return route.fulfill({status:404}); }
  });
  await page.goto('http://mur.test/');
  await page.waitForFunction(()=>last?.vue?.Live === true);
  await page.evaluate(()=>document.fonts.ready);
  await page.screenshot({path:join(out,'mur-replay-debut.png')});
  await page.evaluate(()=>{
    const samples=[], tasks=[];
    let active=true, previous=null, start=performance.now(), maxNodes=0;
    function frame(t){
      if(!active)return;
      if(previous!==null)samples.push(t-previous);
      previous=t;
      maxNodes=Math.max(maxNodes,document.querySelectorAll('.trafficItem').length);
      requestAnimationFrame(frame);
    }
    let observer;
    try{observer=new PerformanceObserver(list=>tasks.push(...list.getEntries().map(e=>e.duration)));observer.observe({type:'longtask'});}catch{}
    requestAnimationFrame(frame);
    window.__finishMurReplay=()=>{
      active=false;observer?.disconnect();
      return {elapsedMs:performance.now()-start,samples,longTasks:tasks,maxTrafficNodes:maxNodes};
    };
  });
  origin=performance.now();
  await page.waitForTimeout(duration);
  const measured=await page.evaluate(()=>window.__finishMurReplay());
  const elapsed=performance.now()-origin;origin=null;
  await page.screenshot({path:join(out,'mur-replay-fin.png')});
  const summary=values=>{
    const s=[...values].sort((a,b)=>a-b);
    const p=q=>s.length?s[Math.max(0,Math.ceil(q*s.length)-1)]:null;
    return {n:s.length,p50:p(.5),p95:p(.95),p99:p(.99),max:p(1)};
  };
  const intervals=a=>a.slice(1).map((x,i)=>x-a[i]);
  const report={source:data.source,recordingStartSeconds:data.startSeconds,durationMs:duration,
    environment:{commit:process.env.GITHUB_SHA||null,browser:browser.version(),platform:process.platform,headless:!process.argv.includes('--show'),viewport:'1920x1080'},
    raf:{...summary(measured.samples),fps:measured.samples.length*1000/measured.elapsedMs,over33ms:measured.samples.filter(x=>x>33.4).length,over50ms:measured.samples.filter(x=>x>50).length},
    longTasks:summary(measured.longTasks),maxTrafficNodes:measured.maxTrafficNodes,
    polling:{vue:summary(intervals(requests.vue)),traffic:summary(intervals(requests.traffic)),elapsedMs:elapsed},
    errors,limit:'Cadence requestAnimationFrame et polling local simulé : pas de FPS LMU, de latence réseau réelle ni de mesure CPU SimHub.'};
  writeFileSync(join(out,'mur-replay-mesures.json'),JSON.stringify(report,null,2));
  console.log(JSON.stringify(report));
  assert.deepEqual(errors,[]);
  assert.ok(measured.samples.length>0 && requests.traffic.length>1 && requests.vue.length>1,'Mesure incomplète');
  assert.ok(measured.maxTrafficNodes>0,'Aucune voiture rendue');
} finally { await browser.close(); }
