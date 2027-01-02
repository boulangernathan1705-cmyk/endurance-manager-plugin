// Fixture transport only: the production page must never use demo data in live mode.
import { createServer } from 'node:http';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import assert from 'node:assert/strict';
const { chromium }=createRequire(import.meta.url)('playwright');
const pageHtml=readFileSync(new URL('../src/ecran/dash-lab.html',import.meta.url));
const layoutScript=readFileSync(new URL('../src/ecran/layout-engine.js',import.meta.url));
let fixture=null, trafficFixture=null, fastOverride=null, slowRequests=0, fastRequests=0, streamFrames=0, streams=0, noStream=false, et=0;
const fastBody=()=>JSON.stringify(fixture?{at:Date.now(),et:(et+=1/60),session:fixture.SessionCode,track:fixture.Track,car:fixture.Model,speed:fixture.Speed,gear:fixture.Gear,rpm:fixture.EngineRpm,rpmMax:fixture.EngineRpmMax,delta:fixture.DashDelta,power:fixture.Dash?.motorPower,lapTime:fixture.Dash?.lapTime,pitLimiter:false,inPits:false,...fastOverride}:null);
const server=createServer((req,res)=>{
 if(req.url==='/ecran/layout-engine.js'){res.setHeader('content-type','text/javascript');return res.end(layoutScript)}
 // The plugin pushes each new LMU frame on one open stream (Server-Sent Events); the fixture pushes at 60 Hz.
 if(req.url.startsWith('/ecran/dash-flux')){if(noStream){res.statusCode=404;return res.end()}streams++;res.writeHead(200,{'content-type':'text/event-stream','cache-control':'no-store'});res.write('retry: 500\n\n');const timer=setInterval(()=>{streamFrames++;res.write('data: '+fastBody()+'\n\n')},1000/60);req.on('close',()=>clearInterval(timer));return}
 if(req.url.startsWith('/ecran/dash-fast')){fastRequests++;res.setHeader('content-type','application/json');return res.end(fastBody())}
 if(req.url.startsWith('/ecran/dash-vue')){slowRequests++;res.setHeader('content-type','application/json');return res.end(JSON.stringify({vue:fixture?{...fixture,UpdatedAt:Date.now(),InputAt:fixture.InputAt??Date.now()}:null,traffic:trafficFixture?{...trafficFixture,at:Date.now()}:null}))}
 res.setHeader('content-type','text/html');res.end(pageHtml)
});
await new Promise(r=>server.listen(0,'127.0.0.1',r));
const browser=await chromium.launch({headless:true});
const page=await browser.newPage({viewport:{width:1280,height:820}});
const errors=[];page.on('pageerror',e=>errors.push(String(e)));
try{
 await page.goto('http://127.0.0.1:'+server.address().port+'/ecran/dash-lab.html');
 const widget=id=>page.locator('[data-id="'+id+'"]');
  async function checkGeometry(p){
   const g=await p.evaluate(()=>{
    const nodes=[...document.querySelectorAll('#stage .widget')],box=id=>nodes.find(n=>n.dataset.id===id)?.getBoundingClientRect();
    const pairs=[];for(let i=0;i<nodes.length;i++)for(let j=i+1;j<nodes.length;j++){const a=nodes[i].getBoundingClientRect(),b=nodes[j].getBoundingClientRect();if(Math.min(a.right,b.right)-Math.max(a.left,b.left)>.8&&Math.min(a.bottom,b.bottom)-Math.max(a.top,b.top)>.8)pairs.push(nodes[i].dataset.id+'/'+nodes[j].dataset.id)}
    const stage=document.querySelector('#stage').getBoundingClientRect(),delta=box('delta'),gear=box('gear'),flag=box('flag'),race=box('race'),weather=box('weather'),fuel=box('ve')||box('fuel');
    return {pairs,side:race.width/stage.width,right:weather.width/stage.width,deltaBottom:delta?Math.abs(delta.bottom-fuel.bottom):0,flagAbove:!flag||flag.bottom<=gear.top+.8};
   });assert.deepEqual(g.pairs,[]);assert.ok(g.side>.35&&g.right>.35,JSON.stringify(g));assert.ok(g.deltaBottom<1,JSON.stringify(g));assert.ok(g.flagAbove,JSON.stringify(g));
  }
 assert.equal(await page.locator('#simulation').isChecked(),false);
 assert.match(await widget('gear').textContent(),/—/);
 assert.doesNotMatch(await widget('vehicle').textContent(),/91%|482°/);
 for(const category of ['hyh','hy','lmp2','lmp3','gte','gt3']){
  const ve=['hyh','hy','gt3'].includes(category);
  fixture={Live:true,SessionCode:10,Place:'P8 / 16',PlaceShort:'P8',Gear:'3',Speed:'187',EngineRpm:6721,EngineRpmMax:8500,DashDelta:-.217,BestLap:'2:01.123',LastSectors:['32.456','40.123','48.544'],BestSectors:['32.400','40.123','48.500'],Tyres:['S','M','H','W'].map((GameCompound,i)=>({GameCompound,LeftValue:87-i,GameTemp:80+i,GameBrake:400+i})),Fuel:'31.2 L',FuelLapsLeft:'9.3',Energy:ve?'31 %':'31.2 L',EnergyLabel:ve?'ÉNERGIE VIRTUELLE':'CARBURANT',EnergyFill:.31,EnergyLapsLeft:'7.2',RatioOptimal:ve?.75:null,Dash:{category,pitPlan:{ratio:.8},rejoinLoss:62.1,rejoinPlace:8,fuelFill:.43,water:92,oil:103,map:'120 kW',lapTime:38.627,wet:12,rain:5,motorPower:80,motorPowerScale:200,forecast:[{current:true,sky:'Partiellement nuageux',rain:'0%'},{seconds:45,sky:'Rain',rain:'50%'}]}};
  await page.waitForFunction(c=>document.getElementById('car').value===c&&document.querySelector('[data-id="gear"]')?.textContent.includes('3'),category);
  const tyres=await widget('vehicle').locator('svg text').allTextContents();
  assert.deepEqual(tyres,['87%','S','80°','400°','86%','M','81°','401°','85%','H','82°','402°','84%','W','83°','403°']);
   // Same displayed temperature, different native optimal values: each wheel has its own colour.
   const originalTyres=fixture.Tyres;
   fixture.Tyres=[{...originalTyres[0],GameTemp:80,GameOptimalTemp:110},{...originalTyres[1],GameTemp:80,GameOptimalTemp:80},{...originalTyres[2],GameTemp:80,GameOptimalTemp:50,LeftValue:.4},{...originalTyres[3],GameTemp:80,GameOptimalTemp:null}];
   await page.waitForFunction(()=>{const t=[...document.querySelectorAll('[data-id="vehicle"] svg text')].filter(n=>n.textContent==='80°');return t.map(n=>n.getAttribute('fill')).join(',')==='#60a5fa,#65d5a1,#f87171,#f3f5f8'});
   assert.equal(await widget('vehicle').locator('svg text').filter({hasText:/^0%$/}).getAttribute('fill'),'#ff5964');
   fixture.Tyres=fixture.Tyres.map((t,i)=>i===1?{...t,Off:true}:t);
   await page.waitForFunction(()=>{const t=[...document.querySelectorAll('[data-id="vehicle"] svg text')].map(n=>n.textContent);return !t.includes('M')&&!t.includes('86%')&&!t.includes('401°')});
   fixture.Tyres=originalTyres;
   fixture.DamageKnown=true;fixture.Dents=[0,1,2,-1,255,0,0,0];fixture.WingKnown=true;fixture.WingOff=true;
   fixture.SuspensionDamage=[0,.2,null,.4];
   await page.waitForFunction(()=>{const root=document.querySelector('[data-id="vehicle"]');const c=i=>root?.querySelector('[data-dent="'+i+'"]')?.getAttribute('stroke');return c(0)==='#95a7bb'&&c(1)==='#ff7f00'&&c(2)==='#ef4444'&&c(3)==='#343a4c'&&c(4)==='#343a4c'&&root?.querySelector('[data-wing]')?.getAttribute('fill')==='#ff5964'});
   fixture.WingKnown=false;await page.waitForFunction(()=>document.querySelector('[data-id="vehicle"] [data-wing]')?.getAttribute('fill')==='#343a4c');
   fixture.DamageKnown=false;await page.waitForFunction(()=>document.querySelector('[data-id="vehicle"] [data-dent="1"]')?.getAttribute('stroke')==='#343a4c');

   await page.waitForFunction(()=>document.querySelector('[data-id="vehicle"]')?.textContent.includes('86%'));

  assert.match(await widget('speed').textContent(),/187/);
  assert.match(await widget('delta').textContent(),/−0,217/);
  assert.equal(await widget('delta').evaluate(el=>parseFloat(el.style.height)),62);
  assert.match(await widget('weather').textContent(),/ACTUEL/);
  assert.match(await widget('weather').textContent(),/\+45 s/);
  assert.doesNotMatch(await widget('weather').textContent(),/Partiellement/);
  assert.match(await widget('fuel').textContent(),/31.2 L/);assert.match(await widget('fuel').textContent(),/~9.3 T/);if(ve)assert.match(await widget('ve').textContent(),/~7.2 T/);
  assert.equal(await widget('ve').count(),ve?1:0);
  const ratio=widget('finish').locator('[data-ratio="optimal"] text');assert.equal(await ratio.count(),ve?1:0);
  if(ve){assert.equal(await ratio.textContent(),'RATIO 0,75');assert.equal(await ratio.getAttribute('font-size'),'10.5');assert.equal(await ratio.getAttribute('y'),'18');}
  assert.equal(await widget('finish').locator('svg text').count(),ve?9:8);
  assert.doesNotMatch(await widget('finish').textContent(),/RATIO MENU LMU/);
  assert.match(await widget('window').textContent(),/P8 · ~62,1 s/);
  assert.equal(await widget('hybrid').count(),category==='hyh'?1:0);await checkGeometry(page);
   fixture={...fixture,CurrentLap:23,StintLaps:'4',EnergyStintLaps:12,DashTimeLeft:'00:00',Finish:0,Dash:{...fixture.Dash,maxLaps:76,timeOfDay:52320}};
   await page.waitForFunction(()=>{const t=document.querySelector('[data-id="race"]')?.textContent||'';return t.includes('00:00')&&t.includes('23 / 76')&&t.includes('12')&&t.includes('14:32')});
   for(const [status,label] of [[1,'ARRIVÉE'],[2,'ABANDON'],[3,'DSQ']]){
    fixture.Finish=status;await page.waitForFunction(label=>document.querySelector('[data-id="race"]')?.textContent.includes(label),label);
   }
   fixture.Finish=0;fixture.EnergyStintLaps=null;fixture.Dash.maxLaps=2147483647;
   await page.waitForFunction(()=>{const t=document.querySelector('[data-id="race"]')?.textContent||'';return !t.includes('23 / 76')&&t.includes('23')&&t.includes('—')});

 }
 // New shared energy model: explicit unavailable versus startup estimate; no exact-HUD claim.
 fixture={...fixture,EnergyLabel:'ÉNERGIE VIRTUELLE',CurrentLap:20,SafeLaps:1.4,Dash:{...fixture.Dash,category:'gt3',energyModel:{version:1,hasVe:true,fuelLaps:10,veLaps:7.2,fuelLapsSource:'LMU_EXPECTED_USAGE',veLapsSource:'EM'},pitEndLap:21,invalid:true,sectorLive:[{time:32.5,reference:33,invalid:false},{time:null,reference:40,invalid:false},{time:null,reference:48,invalid:false}]}};
 await page.waitForFunction(()=>document.querySelector('[data-id="fuel"]')?.textContent.includes('~10,0 T')&&document.querySelector('[data-id="window"]')?.textContent.includes('T21')&&document.querySelector('[data-id="sectors"]')?.textContent.includes('32,500'));
 assert.match(await widget('ve').textContent(),/~7,2 T/);
 assert.equal(await widget('timing').locator('svg text').nth(1).getAttribute('fill'),'#ff5964');
 fixture.Dash.energyModel.veLaps=null;fixture.Dash.pitEndLap=null;fixture.Dash.invalid=false;
 await page.waitForFunction(()=>document.querySelector('[data-id="ve"]')?.textContent.includes('— T')&&document.querySelector('[data-id="window"]')?.textContent.includes('ATTENTE CONSOMMATION'));
 fixture.CurrentLap=8;fixture.Dash.pitEndLap=12;fixture.Dash.energyModel.remainingStops=1;
 fixture.Dash.pitOptions=[8,9,10,11,12].map((lap,i)=>({lap,feasible:true,veTarget:100-5*i,fuelTarget:65-3*i}));
 await page.waitForFunction(()=>{const t=document.querySelector('[data-id="window"]')?.textContent||'';return t.includes('T8')&&t.includes('100%')&&t.includes('T12')&&t.includes('80%')&&t.includes('UNDERCUT')&&t.includes('OVERCUT')});
 assert.doesNotMatch(await widget('window').textContent(),/AUTONOMIE AVEC MARGE/);
 await checkGeometry(page);
 fixture.Dash.pitOptions[0]={lap:8,feasible:false,veTarget:null};
 await page.waitForFunction(()=>document.querySelector('[data-id="window"]')?.textContent.includes('×'));
 fixture.CurrentLap=13;
 await page.waitForFunction(()=>document.querySelector('[data-id="window"]')?.textContent.includes('FIN ESTIMÉE DÉPASSÉE'));
 fixture.CurrentLap=8;
 delete fixture.Dash.pitOptions;
 delete fixture.Dash.energyModel;delete fixture.Dash.pitEndLap;delete fixture.Dash.sectorLive;delete fixture.Dash.invalid;
 // Same known category, different native capabilities: adapt the stock row, not the driver's saved coordinates.
 fixture={...fixture,Class:'LMP2',TC:'4',TCCut:'2',TCSlip:'3',ABS:'1',Bias:'52.5',Dash:{...fixture.Dash,category:'lmp2',tcMax:8,cutMax:0,slipMax:6,absMax:0,mapMax:1,mapLevel:1,map:'Course',hybridMap:false,motorPower:undefined}};
 await page.waitForFunction(()=>document.querySelector('[data-id="tc"]')?.textContent.includes('4')&&document.querySelector('[data-id="tcslip"]')&&!document.querySelector('[data-id="tccut"]'));
 assert.match(await widget('bb').textContent(),/52,5/);
 assert.equal(await widget('bb').locator('path[stroke="#d4ad60"]').count(),0);
 assert.match(await widget('map').textContent(),/Course/);await checkGeometry(page);
 fixture.TC='99';fixture.Dash.tcMax=6;
 await page.waitForFunction(()=>document.querySelector('[data-id="tc"]')?.textContent.includes('—'));
 fixture={...fixture,Class:'Hypercar',TC:'4',Dash:{...fixture.Dash,category:'hyh',tcMax:10,cutMax:6,slipMax:6,absMax:0,mapMax:5,mapLevel:3,map:'30kW',hybridMap:true,motorPower:60}};
 await page.waitForFunction(()=>document.querySelector('[data-id="hy"]')?.textContent.includes('30')&&!document.querySelector('[data-id="map"]'));await checkGeometry(page);
 fixture.Dash.mapMax=10;fixture.Dash.map='60kW';
 await page.waitForFunction(()=>document.querySelector('[data-id="hy"]')?.textContent.includes('60'));
 // LMU 1.5 Innovative / unknown class: validated layout, only what the game gives (maxima, VE, battery). Nothing invented.
 for(const [category,dash,ve,expected] of [
  ['inn',{tcMax:10,cutMax:0,slipMax:0,absMax:4,mapMax:0,hybridMap:false},false,['tc','abs','bb']],
  ['auto',{tcMax:6,cutMax:6,slipMax:0,absMax:0,mapMax:5,motorPower:60,hybridMap:true},true,['tc','tccut','bb','hy']]]){
  fixture={...fixture,Class:'Mystery',Energy:ve?'40 %':'50.0 L',EnergyLabel:ve?'ÉNERGIE VIRTUELLE':'CARBURANT',Dash:{...fixture.Dash,category,motorPower:undefined,...dash}};
  await page.waitForFunction(c=>document.getElementById('car').value===c,category);
  for(const id of ['tc','tccut','tcslip','abs','bb','map','hy'])assert.equal(await widget(id).count(),expected.includes(id)?1:0,category+' '+id);
  assert.equal(await widget('ve').count(),ve?1:0);
  assert.equal(await widget('hybrid').count(),dash.motorPower?1:0);
  assert.equal(await widget('gear').count(),1);assert.equal(await widget('fuel').count(),1);await checkGeometry(page);
 }
 // The fast path must not rebuild the speed SVG or touch slow frames. A slower response must not overwrite it.
 await page.evaluate(()=>{window.speedNode=document.querySelector('[data-id="speed"] svg');window.deltaNode=document.querySelector('[data-id="delta"] svg');window.tyreNode=document.querySelector('[data-id="vehicle"] svg')});
 fastOverride={speed:263,gear:'6',rpm:8110,delta:.123,lapTime:40.125};
 await page.waitForFunction(()=>document.querySelector('[data-id="speed"]')?.textContent.includes('263'));
 assert.match(await widget('gear').textContent(),/6/);assert.match(await widget('timing').textContent(),/0:40.125/);
 assert.match(await widget('delta').textContent(),/\+0,123/);
 const a=streamFrames,b=slowRequests,c=fastRequests;await page.waitForTimeout(1200);
 assert.ok(streamFrames-a>30 && streamFrames-a>slowRequests-b,'pushed fast frames more frequent than slow requests');
 assert.equal(fastRequests,c,'no polling while the pushed stream is open');assert.equal(streams,1,'one stream for the page');
 assert.match(await page.locator('#liveTag').textContent(),/LMU EN DIRECT · [1-9][0-9]* Hz/);
 assert.match(await widget('speed').textContent(),/263/);
 assert.equal(await page.evaluate(()=>window.speedNode===document.querySelector('[data-id="speed"] svg')&&window.deltaNode===document.querySelector('[data-id="delta"] svg')&&window.tyreNode===document.querySelector('[data-id="vehicle"] svg')),true);
 fastOverride={at:Date.now()-1000};await page.waitForFunction(()=>document.querySelector('[data-id="speed"]')?.textContent.includes('187'));assert.match(await widget('gear').textContent(),/3/);
 fixture.InputAt=Date.now()-2000;await page.waitForFunction(()=>document.querySelector('[data-id="speed"]')?.textContent.includes('—'));delete fixture.InputAt;
 // Verify configured shift cue, fallback and suppression on the last known gear.
 const sh={source:'simhub',threshold:7800,maxGear:6,zone1:0,zone2:0};
 const expectShift=async(level,source)=>{await page.waitForFunction(([l,s])=>{const t=document.querySelector('[data-id="gear"] [data-shift-digit]');return t?.dataset.shiftLevel===String(l)&&t?.dataset.shiftSource===s},[level,source]);};
 fastOverride={gear:'3',rpm:7000,shift:sh};await expectShift(0,'simhub');
 fastOverride={gear:'3',rpm:7600,shift:{...sh,zone2:.5}};await expectShift(1,'simhub');
 fastOverride={gear:'3',rpm:7900,shift:sh};await expectShift(2,'simhub');
 assert.match(await widget('gear').locator('[data-shift-digit]').getAttribute('class'),/em-shift-pulse/);
 fastOverride={gear:'3',rpm:8500,shift:sh};await expectShift(3,'simhub');
 assert.match(await widget('gear').locator('[data-shift-digit]').getAttribute('class'),/em-shift-limit/);
 fastOverride={gear:'4',rpm:6500,shift:sh};await expectShift(0,'simhub');
 fastOverride={gear:'6',rpm:8500,shift:sh};await expectShift(0,'simhub-last');
 fastOverride={gear:'N',rpm:8500,shift:sh};await expectShift(0,'none');
 fastOverride={gear:'R',rpm:8500,shift:sh};await expectShift(0,'none');
 fastOverride={gear:'3',rpm:8500,shift:sh,pitLimiter:true};await expectShift(0,'none');
 fastOverride={gear:'3',rpm:8000,shift:null};await expectShift(1,'lmu-max');
 fastOverride={gear:'3',rpm:8500,shift:null};await expectShift(3,'lmu-max');
 fastOverride={gear:'3',rpm:6500,shift:null};await expectShift(0,'lmu-max');
 fastOverride=null;
 trafficFixture={session:10,front:[{id:2,badge:'HY',color:'#FFE4002B',name:'A Driver',seconds:4.7,metres:70}],rear:[{id:3,badge:'P2',color:'#FF0057B8',name:'B Driver',seconds:3.1,metres:50}]};
 await page.waitForFunction(()=>document.querySelector('[data-id="front"]')?.textContent.includes('4,7 s')&&document.querySelector('[data-id="rear"]')?.textContent.includes('3,1 s'));
 assert.match(await widget('front').textContent(),/DEVANT/);assert.match(await widget('rear').textContent(),/DERRIÈRE/);await checkGeometry(page);
   fixture.SectorFlags=[0,1,0];await page.waitForFunction(()=>document.querySelector('[data-id="flag"]')?.textContent.includes('JAUNE SUR CIRCUIT')&&!document.querySelector('[data-id="front"]')&&document.querySelector('[data-id="rear"]'));await checkGeometry(page);
   fixture.Yellow=true;await page.waitForFunction(()=>document.querySelector('[data-id="flag"]')?.textContent.includes('DRAPEAU JAUNE')&&!document.querySelector('[data-id="front"]')&&!document.querySelector('[data-id="rear"]'));await checkGeometry(page);delete fixture.SectorFlags;delete fixture.Yellow;
 trafficFixture=null;await page.waitForFunction(()=>!document.querySelector('[data-id="front"]')&&!document.querySelector('[data-id="rear"]'));
 fixture=null;
 await page.waitForFunction(()=>document.getElementById('liveTag').textContent.includes('ATTENTE'));
 assert.match(await widget('gear').textContent(),/—/);
 assert.doesNotMatch(await widget('vehicle').textContent(),/87%|91%/);
 await page.locator('#simulation').check();
 assert.match(await page.locator('#liveTag').textContent(),/SIMULATION/);
 assert.match(await widget('gear').textContent(),/5/);
 await page.locator('#simulation').uncheck();
 assert.match(await widget('gear').textContent(),/—/);
 // An older plugin without the stream: the page falls back to polling the same figures.
 noStream=true;fixture={...fixture,Live:true};fastOverride={speed:211};const fallback=await browser.newPage();fallback.on('pageerror',e=>errors.push(String(e)));
 const before=fastRequests;await fallback.goto('http://127.0.0.1:'+server.address().port+'/ecran/dash-lab.html');
 await fallback.waitForFunction(()=>document.querySelector('[data-id="speed"]')?.textContent.includes('211'));await fallback.waitForTimeout(500);assert.ok(fastRequests-before>5,'polling fallback ('+(fastRequests-before)+' requests)');
 await fallback.close();noStream=false;fastOverride=null;fixture=null;
 const pilot=await browser.newPage({viewport:{width:1280,height:720}});
 pilot.on('pageerror',e=>errors.push(String(e)));
 await pilot.goto('http://127.0.0.1:'+server.address().port+'/ecran/dash-lab.html?pilot=1');
 assert.equal(await pilot.locator('header').isVisible(),false);
 assert.equal(await pilot.locator('aside').isVisible(),false);
 assert.equal(await pilot.locator('#simulation').isChecked(),false);
 assert.equal(await pilot.locator('#stage').isVisible(),true);
 const bounds=await pilot.locator('#shell').boundingBox();assert.ok(bounds.width>=1279&&bounds.height>=719,JSON.stringify(bounds));
 assert.equal(await pilot.evaluate(()=>document.documentElement.scrollHeight<=innerHeight&&document.documentElement.scrollWidth<=innerWidth),true);
 await pilot.keyboard.press('Escape');
 assert.equal(await pilot.locator('header').isVisible(),false);
 await pilot.close();
 // The exit phase remains visible after the driver disengages the limiter.
 fixture={...fixture,Live:true,SessionCode:10,Dash:{category:'gt3',pitState:4,inPits:true,garage:false,pitLimiter:false}};
 await page.waitForFunction(()=>document.querySelector('[data-id="pit"]')?.textContent.includes('SORTIE DES STANDS'));
 assert.match(await widget('pit').textContent(),/LIMITEUR INACTIF/);
 assert.match(await widget('finish').textContent(),/TOURS RESTANTS/);
 assert.match(await widget('window').textContent(),/ARRÊT EN COURS/);
 // Partial data is honest: a service timer and planned tyres are not actual service progress.
 fixture={...fixture,Live:true,SessionCode:10,Dash:{category:'gt3',pitState:3,garage:false,boxElapsed:7.2,veDelivered:12.3,tyresRenewed:[true,null,true,null],repairObserved:true,pitPlan:{fuel:'25 L',energy:'80%',tyres:['Soft','NoChange','Wet',null],estimate:42,repairTime:2}}};
 await page.waitForFunction(()=>document.querySelector('[data-id="service"]')?.textContent.includes('7,2 s'));
 assert.match(await widget('service').textContent(),/S \/ = \/ W \/ —/);
 assert.match(await widget('service').textContent(),/PROGRESSION DES INTERVENTIONS NON FOURNIE/);
 assert.match(await widget('service').textContent(),/\+12,3 %/);
 assert.match(await widget('service').textContent(),/2\/4 RENOUVELLEMENTS OBSERVÉS/);
 assert.match(await widget('service').textContent(),/RÉDUCTION DÉGÂTS OBSERVÉE/);
 assert.equal(await widget('gear').count(),0);assert.equal(await widget('delta').count(),0);
 fixture={...fixture,Dash:{...fixture.Dash,garage:true}};
 await page.waitForFunction(()=>!document.querySelector('[data-id="service"]'));
 // Editor uses the same legacy storage geometry, but measures in the chosen 16:9 pixel reference.
 const editor=await browser.newPage({viewport:{width:1440,height:900}});
 editor.on('pageerror',e=>errors.push(String(e)));
 await editor.goto('http://127.0.0.1:'+server.address().port+'/ecran/dash-lab.html');
 await editor.locator('#simulation').check();await editor.locator('#car').selectOption('hyh');await editor.locator('#edit').click();
 await editor.evaluate(()=>{
  items=defaults().map(a=>({...a,visible:['race','weather','timing'].includes(a.id)}));
  for(const [id,r] of [['race',{x:100,y:100,w:300,h:180}],['weather',{x:500,y:100,w:300,h:180}],['timing',{x:900,y:100,w:300,h:180}]]){
   applyRect(items.find(a=>a.id===id),r)
  }
  choose(null);past=[];future=[];save();render();
 });
 const ew=id=>editor.locator('#stage .widget[data-id="'+id+'"]');
 const near=(a,b)=>Math.abs(a-b)<.001;
 const readRect=id=>editor.evaluate(id=>toRef(items.find(a=>a.id===id)),id);
 await ew('race').click({position:{x:10,y:10}});
 assert.equal(await ew('race').locator('.handle').count(),8);
 await editor.keyboard.press('ArrowRight');assert.ok(near((await readRect('race')).x,101));
 await editor.keyboard.press('Shift+ArrowDown');assert.ok(near((await readRect('race')).y,110));
 await editor.locator('#undo').click();assert.ok(near((await readRect('race')).y,100));
 await editor.locator('#redo').click();assert.ok(near((await readRect('race')).y,110));
 await editor.locator('[data-key="x"]').fill('100');await editor.locator('[data-key="x"]').press('Tab');
 assert.ok(near((await readRect('race')).x,100));
 await editor.locator('[data-key="y"]').fill('100');await editor.locator('[data-key="y"]').press('Tab');
 const startBox=await ew('race').boundingBox(),stageBox=await editor.locator('#stage').boundingBox(),u=stageBox.width/1920;
 await editor.mouse.move(startBox.x+startBox.width/2,startBox.y+startBox.height/2);await editor.mouse.down();
 await editor.mouse.move(startBox.x+startBox.width/2+94*u,startBox.y+startBox.height/2+2*u,{steps:5});
 assert.ok(await editor.locator('#layoutGuides line').count()>0);await editor.mouse.up();
 const snapped=await readRect('race');assert.ok(near(snapped.x,196)&&near(snapped.y,100),JSON.stringify(snapped));
 await editor.locator('#magnet').uncheck();
 const right=snapped.x+snapped.w;
 const west=await ew('race').locator('[data-h="w"]').boundingBox();
 await editor.mouse.move(west.x+west.width/2,west.y+west.height/2);await editor.mouse.down();await editor.mouse.move(west.x+west.width/2-20*u,west.y+west.height/2,{steps:4});await editor.mouse.up();
 const resized=await readRect('race');assert.ok(near(resized.x+resized.w,right)&&Math.abs(resized.w-snapped.w-20)<=1,JSON.stringify(resized));
 await editor.locator('[data-act="lock"]').click();const locked=await readRect('race');await editor.keyboard.press('ArrowRight');assert.deepEqual(await readRect('race'),locked);
 await editor.locator('[data-act="lock"]').click();
 await ew('weather').click({modifiers:['Control'],position:{x:10,y:10}});assert.equal(await editor.locator('#stage .widget.selected').count(),2);
 await editor.locator('[data-align="top"]').click();assert.ok(near((await readRect('race')).y,(await readRect('weather')).y));
 const saved=await readRect('race');await editor.locator('#editorZoom').selectOption('2');assert.deepEqual(await readRect('race'),saved);
 await editor.locator('#resolution').selectOption('2560');assert.ok(near((await readRect('race')).w,saved.w*2560/1920));
 await editor.locator('#resolution').selectOption('1920');await editor.locator('#editorZoom').selectOption('1');
 await editor.locator('#view').click();assert.equal(await editor.locator('#layoutGuides').count(),0);
 await editor.reload();await editor.locator('#simulation').check();await editor.locator('#car').selectOption('hyh');await editor.locator('#edit').click();assert.ok(near((await readRect('race')).x,saved.x));
 await editor.close();
 assert.deepEqual(errors,[]);
 console.log('OK six dashs : catégories, gommes par roue, valeurs live, perte de données et simulation séparée');
}finally{await browser.close();await new Promise(r=>server.close(r))}
