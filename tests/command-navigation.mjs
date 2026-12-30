// Test the actual embedded navigation/poll code with deterministic local responses.
import { readFileSync } from 'node:fs';
import assert from 'node:assert/strict';
const html = readFileSync(new URL('../src/ecran/index.html', import.meta.url), 'utf8');
const js = html.split('<script>')[1].split('</script>')[0];
new Function(js);
const between = (start, end) => js.slice(js.indexOf(start), js.indexOf(end, js.indexOf(start)));
const source = between('const canonicalPage =', 'const sectionOf =') + between("let S = null, last = '';", 'const UI =') + between('async function poll() {', 'async function act(');
const run = new Function('assert', `
return (async () => {
  const WIN = false, UI = { page:'displays', seenGuide:true }, document = {hidden:false};
  const calls = [], timers = [], replies = [];
  let renders = 0;
  const save = () => {}, $ = () => ({scrollTop:0}), render = () => {renders++;}, toast = () => {}, uiQuery = () => '';
  const setTimeout = (fn, delay) => {timers.push(delay);return timers.length;}, clearTimeout = () => {};
  const fetch = async url => {calls.push(url);const next = replies.shift(); if(next instanceof Error) throw next; if(typeof next==='function') return next(); return {ok:true,json:async()=>JSON.parse(JSON.stringify(next))};};
  ${source}
  const state = (running, page=null) => ({bb:{running,page},guideDone:true});
  const data = {rows:[{id:'a'}],version:'test'};
  // The plugin opens on Mes affichages (no home page since 30/12/2026): the dashs are read once, with the display state.
  replies.push({...state(true),dashboards:[]}); await poll();
  assert.equal(calls[0],'/etat?lite=1&dash=1&displays=1','first request: display state and dashs, no command rows'); assert.equal(timers.at(-1),0,'schedule one prefetch');
  replies.push(state(true,data)); await poll();
  assert.equal(calls.at(-1),'/etat?lite=1&bb=1&displays=1','one command prefetch alongside the display state'); assert.equal(bbCache.version,'test');
  replies.push(state(true)); await poll();
  assert.equal(calls.at(-1),'/etat?lite=1&displays=1','back to display-only polling'); assert.equal(S.bb.page.version,'test'); assert.equal(timers.at(-1),1500);
  let release;
  replies.push(()=>new Promise(resolve=>{release=()=>resolve({ok:true,json:async()=>state(true,data)});}));
  const navigation=navigate('bb'); assert.equal(calls.at(-1),'/etat?lite=1&bb=1&rows=1'); assert.equal(UI.bbStale,true); assert.equal(S.bb.page.version,'test');
  requestRefresh(); assert.equal(calls.filter(x=>x.includes('bb=1')).length,2); release(); await navigation;
  assert.equal(UI.bbStale,false); assert.equal(timers.at(-1),0,'one queued refresh');
  replies.push(state(true,{error:'technical error'})); await poll();
  assert.equal(UI.bbStale,true);assert.equal(S.bb.page.version,'test');assert.equal(UI.bbError,'technical error');
  replies.push(state(true,data)); await poll();assert.equal(UI.bbStale,false);assert.equal(UI.bbError,'');
  replies.push(new Error('offline'));await poll();assert.equal(UI.offline,true);assert.equal(UI.bbStale,true);
  replies.push(state(false)); await poll();assert.equal(bbCache,null);assert.equal(UI.offline,false);assert.equal(UI.bbStale,false);
  // The new top-level destinations must not request unrelated diagnostics or command rows.
  replies.push(state(false)); await navigate('commands'); assert.equal(calls.at(-1),'/etat?lite=1&profiles=1&bb=1&rows=1&rotary=1'); assert.equal(UI.page,'commands');
  replies.push(state(false)); await navigate('displays'); assert.equal(calls.at(-1),'/etat?lite=1&displays=1','dashs read once, at the start');
  replies.push(state(false)); await poll(); assert.equal(calls.at(-1),'/etat?lite=1&displays=1','then only when their row is open');
  replies.push(state(false)); await navigate('relais'); assert.equal(UI.page,'displays'); assert.equal(UI.rowOpen,'dashs'); assert.equal(calls.at(-1),'/etat?lite=1&dash=1&displays=1');
  replies.push(state(false)); await navigate('team'); assert.equal(calls.at(-1),'/etat?lite=1&team=1');
  replies.push(state(false)); await navigate('settings'); assert.equal(calls.at(-1),'/etat?lite=1&bb=1');
  assert.ok(renders>0);
})()`);
await run(assert);
console.log('Navigation commandes : syntaxe, cache, lecture immédiate, requête unique, erreur et arrêt OK.');
