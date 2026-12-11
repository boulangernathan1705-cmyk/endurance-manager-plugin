// V7.8 : vrai HTML du plugin, données de test uniquement, aucun accès à LMU.
import { readFileSync, mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import assert from 'node:assert/strict';
const { chromium } = createRequire(import.meta.url)('playwright');
const root = new URL('../src/mur/', import.meta.url);
const photos = process.argv.includes('--photos') ? process.argv[process.argv.indexOf('--photos')+1] : null;
const make = (session=10, cls='Hypercar', ve=true) => ({ setup:'Spa_Endurance_V3', vue:{
  Live:true, SessionCode:session, Session:session===10?'Course':session===5?'Qualifications':'Essais', Track:'Spa-Francorchamps', Class:cls, Model:'Toyota GR010 Hybrid', Driver:'Pilote test', TimeLeft:'01:42:18', CurrentLap:18, Place:'P4', TrackTemp:'28°', AirTemp:'21°',
  FullStanding:Array.from({length:24},(_,i)=>({Id:String(i),Visible:true,Us:i===3,Pos:'P'+(i+1),OverallPos:'P'+(i+1),Name:'Pilote '+i,Car:'Toyota GR010 Hybrid',Model:'Toyota GR010 Hybrid',Num:'#'+(i+7),ClassName:cls,ClassColor:'#FFE4002B',Leader:i?'+'+i+'.2':'Leader',OverallGap:i?'+'+i+'.2':'Leader',SelfGap:i===3?'—':String(i-3),BestSeconds:124+i*.1,BestLap:'2:04.123',Last:'2:04.456',Avg5:'2:04.500',S1:'34.123',S2:'53.101',S3:'36.163',Completed:18,Stint:'12',StopCount:'1',Tank:'45 %',TankValue:45,TankKind:ve?'VE':'FUEL',Compounds:['M','M','H','H'],Limits:i===3?1:null,PitLap:i===1?10:null,PitBox:i===1?41.2:null,PitLane:i===1?65.8:null,Penalty:i===2?'DT':null})),
  WallRelative:Array.from({length:7},(_,i)=>({Pos:String(i+1),Classe:'HY',Couleur:'#FFE4002B',Nom:'Pilote '+i,Moi:i===3,Valeur:i===3?'':String(i-3)})),
  WallSettings:['TC','TC Power cut','TC Slip','Répartition des freins','Migration','Cartographie moteur','Niveau de recharge','ARB avant','ARB arrière'].map((Name,i)=>({Key:String(i),Name,Value:String(i+1)})),
  WallMenu:['VIRTUAL ENERGY','FUEL RATIO','FL TIRE','FR TIRE','RL TIRE','RR TIRE','DAMAGE','R WING','GRILLE','F BRAKE DUCT','R BRAKE DUCT','REPLACE BRAKES','DRIVER'].map(Name=>({Name,Text:Name==='RL TIRE'||Name==='RR TIRE'?'Hard':'Medium'})), WallPitEstimate:41.2,
  Tyres:Array.from({length:4},()=>({LeftValue:87,GameTemp:89.2,GameBrake:480,GameCompound:'M',Wear5:'1.2 %'})), Dents:[0,1,0,0,0,0,0,0],DamageKnown:true,
  EnergyLabel:ve?'ÉNERGIE VIRTUELLE':'CARBURANT',Energy:ve?'24.8 %':'18.4 L',EnergyLast:ve?'4.12 %':'3.08 L',EnergyAvg5:ve?'4.20 %':'3.12 L',EnergyStint:ve?'4.18 %':'3.10 L',EnergyLapsLeft:ve?'5.9':'5.9',FuelLapsLeft:'5.9',Fuel:'18.4 L',FuelLast:'3.08 L',FuelAvg5:'3.12 L',FuelStint:'3.10 L',FuelCapacity:75,VeNeeded:207,FuelNeeded:153,RemainingStops:2,TargetStops:1,TargetFuel:1.828,TargetVe:2.416,SafeLaps:5,LapsLeft:'50',LimitThreshold:3,BestLap:'2:04.123',Avg5:'2:04.500',Speed:'246',Gear:'6',Throttle:87,Brake:0,Steer:-12
}});
let current=make(), traffic=null, et=0;
const browser=await chromium.launch({headless:true});
try {
 const page=await browser.newPage({viewport:{width:1920,height:1080}});
 const errors=[];page.on('pageerror',e=>errors.push(String(e)));
 await page.route('http://mur.test/**',async route=>{
  const p=new URL(route.request().url()).pathname;
  if(p==='/vue')return route.fulfill({json:current});
  if(p==='/traffic')return route.fulfill({json:traffic?{...traffic,et:++et*.1}:null});
  if(p==='/place')return route.fulfill({body:'OK'});
  const file=p==='/'?'index.html':p.slice(1);
  try{return route.fulfill({body:readFileSync(new URL(file,root)),contentType:file.endsWith('.html')?'text/html; charset=utf-8':file.endsWith('.css')?'text/css':file.endsWith('.woff2')?'font/woff2':'application/octet-stream'});}catch{return route.fulfill({status:404});}
 });
 await page.goto('http://mur.test/');await page.waitForFunction(()=>document.querySelectorAll('#board tr').length===10);await page.evaluate(()=>document.fonts.ready);
 // Cartes : identité conservée, remontée au-dessus de la voiture dépassée, pas de réanimation sur filtre.
 const motion=await page.evaluate(d=>{
  render(d);const before=document.querySelector('#board tr[data-id="3"]');const next=structuredClone(d);
  const a=next.vue.FullStanding;[a[2],a[3]]=[a[3],a[2]];a[2].Pos=a[2].OverallPos='P3';a[3].Pos=a[3].OverallPos='P4';
  render(next);const up=document.querySelector('#board tr[data-id="3"]'),down=document.querySelector('#board tr[data-id="2"]');
  const result=[up===before,up.dataset.move,down.dataset.move,up.style.zIndex,down.style.zIndex,up.getAnimations().length>0];
  filter='all';render(next);result.push(!up.dataset.move);filter='class';render(d);return result;
 },current);assert.deepEqual(motion,[true,'up','down','5','1',true,true]);
 const records=await page.evaluate(d=>{
  const q=structuredClone(d);q.vue.SessionCode=5;const a=q.vue.FullStanding;
  a.forEach((r,i)=>{r.BestSeconds=125+i;r.BestLap='2:'+String(5+i).padStart(2,'0')+'.000';r.BestS1=35+i*.1;r.S1=String(r.BestS1);});
  a[23].BestS1=32;a[23].S1='32.000';a[0].BestSeconds=120;a[0].BestLap='2:00.000';render(q);
  const best=document.querySelector('#board tr[data-id="0"] .sectorPurple'),me=document.querySelector('#board tr[data-id="3"]');
  const result=[best?.textContent,me?.querySelectorAll('.sectorGreen').length,document.querySelector('#board tr[data-id="0"] td:nth-child(6)').classList.contains('sectorPurple')];
  render(d);return result;
 },current);assert.deepEqual(records,['2:00.000',2,false]);
 const learned=await page.evaluate(()=>{const p={entry:6900,span:300,validated:true,slipIn:230,slipOut:90};return [slipIn(p),slipOut(p),pitOffset(6700,p,7000),pitOffset(250,p,7000)];});assert.deepEqual(learned,[230,90,-200,350]);
 const preview=await page.evaluate(()=>{const p={entry:4570.84,span:550.55431640625,validated:false,preview:true,slipIn:77.8,slipOut:106.42};return [slipIn(p),slipOut(p)];});assert.deepEqual(preview,[77.8,106.42]);
 const universalSpatial=await page.evaluate(()=>{
  const l=1000,p={entry:20,span:110,slipIn:35,slipOut:35,spatial:true,preview:true,validated:false};
  const path=(d,flag,g=p)=>pitPathAt({samples:[{et:1,d,pit:false,state:0,spatialRoute:flag}]},d,l,g,1).path;
  const samples=[];appendSample(samples,1,160,false,0,false,150,true);
  return [path(995,true),path(145,true),path(145,false),path(170,true),path(145,true,{...p,spatial:false,preview:false,validated:true}),samples[0].d,samples[0].rawD];
 });assert.deepEqual(universalSpatial,[true,true,false,false,false,150,160]);
 const universalPriority=await page.evaluate(()=>{
  const previousTraffic=traffic,previousLocked=pitLocked;
  try {
   const catalog={entry:800,span:100,validated:true,slipIn:20,slipOut:20};
   const candidate={entry:20,span:110,slipIn:35,slipOut:35,spatial:true,preview:true,validated:false};
   pitLocked=catalog;traffic={spatialPit:candidate};const dev=pitSpan(1000);
   traffic={};const fallback=pitSpan(1000);
   return [dev===candidate,fallback===catalog,catalog.entry,catalog.validated];
  }finally{traffic=previousTraffic;pitLocked=previousLocked;}
 });assert.deepEqual(universalPriority,[true,true,800,true]);


 const sizes=await page.evaluate(()=>{
  const dims=s=>{const e=document.querySelector(s);return [e.offsetWidth,e.offsetHeight]};
  const scroll=document.querySelector('.timing .scroll').getBoundingClientRect();
  const visible=[...document.querySelectorAll('#board tr')].filter(e=>e.getBoundingClientRect().bottom<=scroll.bottom+0.5).length;
  return {timing:dims('.timing'),strategy:dims('.strategy78'),electronics:dims('#electronicsPanel'),pit:dims('#pitPanel'),traffic:dims('.lanePanel'),relative:dims('#relativeBox').map((x,i)=>i?x+36+2:x),tyres:dims('#tyres'),energy:dims('#energy78'),inputs:dims('#cockpit>section:last-child'),visible,nav:getComputedStyle(document.querySelector('.tabs')).display,footer:!!document.querySelector('footer')};
 });
 assert.deepEqual(sizes.timing,[1430,546]);assert.deepEqual(sizes.strategy,[457,104]);assert.equal(sizes.electronics[0],457);assert.equal(sizes.pit[0],457);assert.equal(sizes.electronics[1]+sizes.pit[1],424);assert.ok(sizes.electronics[1]>=40);assert.deepEqual(sizes.traffic,[1896,150]);assert.deepEqual(sizes.inputs,[457,273]);assert.equal(sizes.nav,'none');assert.equal(sizes.footer,false);assert.equal(sizes.visible,10,JSON.stringify(sizes));
 if(photos){mkdirSync(photos,{recursive:true});await page.screenshot({path:photos+'/mur-v78-course.png'});}
 await page.locator('[data-stop="1"]').click();assert.ok(await page.locator('#pitpop').isVisible());await page.keyboard.press('2');assert.ok(await page.locator('#fuel').isVisible());assert.ok(!(await page.locator('#race').isVisible()));await page.keyboard.press('1');assert.ok(await page.locator('#race').isVisible());
 for(const session of [0,5,10])for(const [cls,ve] of [['LMH',true],['LMDh',true],['Hypercar',true],['LMGT3',true],['LMP2',false],['LMP3',false],['GTE',false]]){
   current=make(session,cls,ve);await page.evaluate(d=>render(d),current);
   const v=await page.evaluate(()=>({headers:[...document.querySelectorAll('#thead th')].map(e=>e.textContent),wear:document.querySelectorAll('#tyres .wear').length,energy:document.querySelector('#energy78').textContent,ve:!!document.querySelector('#energy78 .ve'),strategy:document.querySelector('#context').textContent,counts:[...document.querySelectorAll('#board tr')].every(e=>e.cells.length===document.querySelectorAll('#thead th').length)}));
   assert.equal(v.headers.includes('LIMITES'),session===10);if(session===10)assert.equal(v.headers.at(-1),'LIMITES');
   assert.ok(v.headers.includes(ve?'VE':'CARBURANT'));assert.equal(v.wear>0,session===0);assert.equal(v.ve,ve);assert.equal(v.energy.includes('Moyenne relais'),session!==5);assert.ok(v.energy.includes('Autonomie'));assert.equal(v.strategy.includes('Marge'),session===10);assert.ok(v.counts);
 }
 current=make(10);current.vue.FullStanding[0].Pit='AUX STANDS';current.vue.FullStanding[0].PitBoxNow=8.2;current.vue.FullStanding[0].PitElapsed=23.4;current.vue.FullStanding[1].PitLap=12;current.vue.FullStanding[1].PitBox=28.6;current.vue.FullStanding[1].PitLane=65.8;current.vue.FullStanding[1].Penalty='SG';current.vue.FullStanding[0].TankSource='watch/standings LMU';current.vue.SuspensionDamage=[.296,.223,null,.026];current.vue.FullStanding[0].Car='BMW M Team WRT 2026 #15:WEC';current.vue.FullStanding[0].Model='BMW M Hybrid V8';current.vue.FullStanding[0].Finish=1;current.vue.FullStanding[1].Finish=2;current.vue.FullStanding[2].Car='Proton Competition #9:ELMS';current.vue.FullStanding[2].Model='Oreca 07';current.vue.FullStanding[2].Finish=3;current.vue.FullStanding[4].Car='Proton Competition #99:WEC';current.vue.FullStanding[4].Model='';current.vue.WallMenu[0].Text='100% 49 laps';await page.evaluate(d=>render(d),current);
 const first=page.locator('#board tr').first(),second=page.locator('#board tr').nth(1);
 assert.match(await first.locator('td').nth(2).getAttribute('title'),/BMW M Hybrid V8/);
 assert.ok(!(await first.textContent()).includes('Team WRT'));
 // Logos (08/12/2026) : la marque vient du modèle seulement. Oreca de Proton = logo Oreca ; sans modèle = rond neutre, jamais Porsche.
 const rowN=n=>page.locator('#board tr').nth(n);
 assert.equal(await rowN(2).locator('.carBrand img').getAttribute('alt'),'ORE');
 assert.equal(await rowN(4).locator('.carBrand img').count(),0);assert.equal(await rowN(4).locator('.carBrand .brandUnknown').count(),1);
 assert.ok(!(await rowN(4).locator('td').nth(2).getAttribute('title')).includes('Porsche'));
 // Arrivées : damier pour l'arrivée confirmée (1), jamais pour l'abandon (2) ni la disqualification (3), sans nouvelle colonne.
 assert.equal(await first.locator('.finishFlag').getAttribute('aria-label'),'Course terminée');
 assert.equal(await rowN(1).locator('.finishFlag').count(),0);assert.equal(await rowN(2).locator('.finishFlag').count(),0);
 assert.match(await rowN(2).locator('.carline').textContent(),/Oreca 07/);
 // En-tête : arrivée de notre voiture, abandon, disqualification, chrono à zéro ; « Détails » ajoute puis retire les colonnes.
 const headerFor=async patch=>{current=structuredClone(current);Object.assign(current.vue,patch);return page.evaluate(d=>{render(d);return document.querySelector('#remainingBox').textContent;},current);};
 assert.match(await headerFor({}),/Temps de course restant/);
 // Nouvelle séance (autre code de course) : aucun damier ne passe d'une séance à l'autre.
 const fresh=await page.evaluate(()=>last.vue.FullStanding.map(r=>({...r,Finish:0})));
 assert.match(await headerFor({SessionCode:11,SecondsLeft:-3,FlagOut:false,FullStanding:fresh}),/Temps écoulé.*0:00:00/);await page.waitForFunction(()=>last.vue.SessionCode===11&&document.querySelectorAll('#board .finishFlag').length===0);
 assert.match(await headerFor({SecondsLeft:-3,FlagOut:true}),/Dernier tour/);
 assert.match(await headerFor({Finish:2}),/Abandon/);assert.match(await headerFor({Finish:3}),/Disqualifié/);
 assert.match(await headerFor({Finish:1}),/Course terminée/);
 assert.match(await headerFor({Finish:0,RaceLapsLeft:12}),/Tours de course restants.*12 T/);
 const before=await page.locator('#thead th').count();await page.locator('[data-details]').click();
 assert.deepEqual(await page.evaluate(()=>[...document.querySelectorAll('#thead th')].slice(5,8).map(e=>e.textContent)),['DERNIER','MEILLEUR','MOY 5T']);
 if(photos){current.vue.Finish=1;await page.waitForFunction(()=>document.querySelector('#remainingBox').textContent.includes('terminée'));await page.screenshot({path:photos+'/mur-v10-arrivees-details.png'});delete current.vue.Finish;await page.waitForFunction(()=>!document.querySelector('#remainingBox').textContent.includes('terminée'));}
 await page.locator('[data-details]').click();assert.equal(await page.locator('#thead th').count(),before);await headerFor({Finish:0});
 assert.equal(await first.locator('.pilotline').locator(':scope > *').first().getAttribute('class'),'carBrand');
 assert.equal(await first.locator('.carBrand img').getAttribute('alt'),'BMW');
 assert.equal(await first.locator('td').nth(3).textContent(),'—');
 assert.deepEqual(await page.evaluate(()=>[...document.querySelectorAll('#thead th')].slice(2,5).map(e=>e.textContent)),['Pilote','LEADER','RELATIF']);
 assert.equal(await first.locator('.pitstate .pitBoxT').textContent(),'8.2 s');
 assert.equal(await first.locator('.pitstate .pitLaneT').textContent(),'23.4 s');
 assert.equal((await second.locator('.state.stop').textContent()).replace(/\s+/g,' ').trim(),'T12 28.6 s 65.8 s');
 assert.equal(await second.locator('.state.stop .pitBoxT').evaluate(e=>getComputedStyle(e).color),'rgb(250, 204, 21)');
 assert.equal(await second.locator('.state.penalty').textContent(),'SG');
 assert.equal(await page.locator('#board tr').first().locator('.pitstate').count(),1);
 assert.equal(await page.locator('#board tr').first().locator('.tank').getAttribute('title'),'VE · watch/standings LMU');
 assert.equal(await page.locator('#board tr').first().locator('.compounds4').evaluate(e=>getComputedStyle(e).gridTemplateColumns.split(' ').length),2);
 assert.equal(await page.locator('#pitBox .pitTyreGrid .line').count(),4);
 assert.equal(await page.locator('#pitPanel>.heading').evaluate(e=>getComputedStyle(e).display),'flex');
  assert.equal(await page.locator('#pitBox .pitTyreGrid .line span').count(),0);
  assert.deepEqual(await page.locator('#pitBox .pitTyreGrid .line').evaluateAll(es=>es.map(e=>e.dataset.k)),['FL TIRE','FR TIRE','RL TIRE','RR TIRE']);
 assert.match(await page.locator('#pitBox .line[data-k="EST"]').textContent(),/Durée du pit78.4 s/);
 {const same=structuredClone(current);same.vue.WallMenu.forEach(r=>{if(/ TIRE$/.test(r.Name))r.Text='Medium';});await page.evaluate(d=>render(d),same);assert.equal(await page.locator('#pitBox .pitTyreGrid .line').count(),4);await page.evaluate(d=>render(d),current);}
 assert.equal(await page.locator('#pitBox .pitTyreGrid').evaluate(e=>getComputedStyle(e).gridTemplateColumns.split(' ').length),2);
 // The normal 13-line menu must fit the fixed frame, with its heading and 2x2 tyres intact.
 assert.deepEqual(await page.locator('#pitBox .pitTyreGrid .line b').allTextContents(),['Medium','Medium','Hard','Hard']);
 assert.equal(await page.locator('#pitBox .line').count(),current.vue.WallMenu.length+1);
 assert.equal(await page.locator('#pitBox').evaluate(e=>getComputedStyle(e).overflowY),'hidden');
 assert.ok(await page.locator('#pitBox').evaluate(e=>[...e.querySelectorAll('.line')].every(x=>x.getBoundingClientRect().bottom<=e.getBoundingClientRect().bottom+1)));
 assert.equal(await page.locator('.damageCar [data-dent]').count(),8);
 assert.equal(await page.locator('.damageCar [data-dent="1"] title').textContent(),'Avant gauche');
 assert.equal(await page.locator('.damageCar [data-dent="1"]').getAttribute('stroke'),'#ff7f00');
 assert.equal(await page.locator('.suspensionMark').count(),4);
 assert.match(await page.locator('.suspensionMark[data-corner="AVG"] title').textContent(),/29.6 %/);
 assert.match(await page.locator('.suspensionMark[data-corner="ARG"] title').textContent(),/indisponible/);
 assert.equal(await page.locator('.damageCar span').count(),0);
 assert.equal(await page.locator('#electronicsBox .line').count(),current.vue.WallSettings.length);assert.ok(await page.locator('#electronicsBox .group').count()>0);assert.equal(await page.locator('#electronicsPanel').evaluate(e=>e.parentElement.className),'right');assert.ok(await page.locator('#pitBox .group').count()>0);
 await headerFor({SessionCode:10,Finish:0,FlagOut:false,RaceLapsLeft:null});
 traffic={track:'Spa-Francorchamps',session:10,length:7000,me:3,dist:1000,sector:0,sectors:[0,0,0],yellow:false,cars:[[3,1000,0,false,0],[1,1400,0,false,0],[2,900,1,false,0]],inputs:[72,19,-8,220]};
 await page.waitForFunction(()=>document.querySelectorAll('.trafficItem').length===3&&document.querySelector('#pedals').textContent.includes('72'));
 // Fast relative must update without changing the slower vue snapshot, and survive a slow redraw.
 traffic.relative=current.vue.WallRelative.map(r=>({...r}));
 traffic.relative[2].Valeur='-0.7';
 await page.waitForFunction(()=>document.querySelector('#relativeBox').textContent.includes('-0.7'));
 await page.evaluate(d=>render(d),current);
 assert.ok((await page.locator('#relativeBox').textContent()).includes('-0.7'));
 traffic.relative[2].Valeur='-0.2';
 await page.waitForFunction(()=>document.querySelector('#relativeBox').textContent.includes('-0.2'));
 delete traffic.relative;
 await page.waitForFunction(()=>!document.querySelector('#relativeBox').textContent.includes('-0.2'));
 assert.ok(await page.locator('.trafficItem.pit').count()===1);
 assert.equal(await page.locator('.lanePanel .heading').count(),0);
 assert.equal(await page.locator('.road').evaluate(e=>e.offsetHeight),64);
 assert.equal(await page.locator('.centerline').evaluate(e=>getComputedStyle(e).borderLeftStyle),'solid');
 assert.equal(await page.locator('.centerline').evaluate(e=>e.offsetHeight),72);
 assert.equal(await page.locator('.pitRoad:visible').count(),0);
 assert.ok(await page.locator('#pitUnmapped').isVisible());
 const tops=await page.locator('.trafficItem').evaluateAll(nodes=>nodes.map(e=>({pit:e.classList.contains('pit'),top:e.offsetTop})));
 assert.ok(tops.filter(x=>!x.pit).every(x=>x.top===51));assert.ok(tops.filter(x=>x.pit).every(x=>x.top===111));
 // Own class shows class position in squares; others are dots on a single upper line.
 traffic.cars=[[3,1000,0,false,0],[1,1001,0,false,0],[2,900,1,false,0]];
 await page.waitForFunction(()=>document.querySelector('.trafficItem[data-id="1"].crowded'));
 current.vue.FullStanding[4].ClassName='LMGT3';current.vue.FullStanding[5].ClassName='LMP2';await page.evaluate(d=>render(d),current);
 traffic.cars=[[3,1000,0,false,0],[1,1001,0,false,0],[4,1002,0,false,0],[5,1003,0,false,0],[2,900,1,false,0]];
 await page.waitForFunction(()=>document.querySelector('.trafficItem[data-id="4"]')&&document.querySelector('.trafficItem[data-id="5"]'));
 const classTops=await page.locator('.trafficItem:not(.pit)').evaluateAll(es=>Object.fromEntries(es.map(e=>[e.dataset.id,e.offsetTop])));
 assert.equal(classTops['3'],51);assert.equal(classTops['1'],75);assert.equal(classTops['5'],30);assert.equal(classTops['4'],30);
 assert.equal(await page.locator('.classLane').count(),0);
 assert.equal(await page.locator('.trafficItem[data-id="3"] .tag').textContent(),'4');
 assert.equal(await page.locator('.trafficItem[data-id="4"] .tag').textContent(),'');
 assert.equal(await page.locator('.trafficItem[data-id="5"] .tag').textContent(),'');
 // In GT3, the fastest class leader is identified, own class P1 remains a square.
 current.vue.Class='LMGT3';current.vue.FullStanding[3].ClassName='LMGT3';current.vue.FullStanding[4].Pos='P1';traffic.cars=[[3,1000,0,false,0],[4,2000,0,false,0],[0,2500,0,false,0],[1,3000,0,false,0]];await page.evaluate(d=>render(d),current);
 await page.waitForFunction(()=>document.querySelector('.trafficItem[data-id="0"].leader'));
 assert.equal(await page.locator('.trafficItem[data-id="0"] .tag').textContent(),'1');assert.equal(await page.locator('.trafficItem[data-id="4"] .tag').textContent(),'1');assert.equal(await page.locator('.trafficItem[data-id="4"].other').count(),0);assert.equal(await page.locator('.trafficItem[data-id="1"] .tag').textContent(),'');
 current.vue.Class='Hypercar';current.vue.FullStanding[3].ClassName='Hypercar';current.vue.FullStanding[4].Pos='P5';traffic.cars=[[3,1000,0,false,0],[1,1001,0,false,0],[4,1002,0,false,0],[5,1003,0,false,0],[2,900,1,false,0]];await page.evaluate(d=>render(d),current);
 // Mixed category view: one value per car and explicit energy type.
 current.vue.FullStanding[5].TankKind='FUEL';await page.evaluate(d=>render(d),current);await page.locator('[data-filter="all"]').click();
 assert.ok((await page.locator('#thead').textContent()).includes('NIVEAU'));
 assert.equal(await page.locator('#board .tank i').count(),0);
 await page.locator('[data-filter="class"]').click();
 // Bouclage du tour et bornes estimées après deux observations concordantes.
 const checks=await page.evaluate(()=>{
   const s=[{et:1,d:6990,pit:false},{et:1.2,d:10,pit:false}];
   const midpoint=sampleAt(s,1.1,7000),stale=sampleAt(s,2,7000,false);
   const saved=traffic;traffic={...saved,pit:{entry:6800,boxes:300}};pitLocked=null;pitSaved=null;pitOfficialEntry=null;pitFixedEntry=null;pitFixedExit=null;
   pitEdges.entry.length=pitEdges.exit.length=0;
   const boxOnly=pitSpan(7000);
   pitEdges.entry.push(6800);pitEdges.exit.push(250);const unconfirmed=pitSpan(7000);
   pitEdges.exit.push(252);const exitOnly=pitSpan(7000),fixedExit=pitFixedExit;
   // Raw entrance can change while exit remains fixed: require two matching entrance samples.
   traffic={...saved,pit:{entry:1500,boxes:300}};pitEdges.entry.push(6802);pitEdges.exit.push(500);
   const confirmed=pitSpan(7000);
   renderPitRoad(7000,0,3500,d=>930+d/3500*906);
   const width=[...document.querySelectorAll('.pitRoad')].filter(e=>!e.hidden).reduce((sum,e)=>sum+e.offsetWidth,0);
   traffic={...saved,pit:{entry:1500,boxes:600}};pitEdges.exit.push(500);const stable=pitSpan(7000);
   traffic=saved;return {midpoint,stale,boxOnly,unconfirmed,exitOnly,fixedExit,confirmed,width,stable};
 });
 assert.ok(Math.min(checks.midpoint,7000-checks.midpoint)<.01);assert.equal(checks.stale,10);
 // Avant confirmation en piste : la mesure LMU, en pointillés (entrée + dernier stand + 25 m).
 assert.deepEqual(checks.boxOnly,{entry:6800,span:325,official:false,provisional:true});assert.equal(checks.unconfirmed.provisional,true);assert.equal(checks.exitOnly.provisional,true);assert.equal(checks.confirmed.official,true);assert.equal(checks.fixedExit,251);assert.equal(checks.confirmed.entryOfficial,false);assert.equal(checks.confirmed.entry,6801);assert.equal(checks.confirmed.span,450);
 assert.ok(checks.width>0&&checks.width<300);assert.deepEqual(checks.stable,checks.confirmed);
 // Both slips use the exact drawn curve, with the delayed scoring state and no false pit request.
 const pitChecks=await page.evaluate(()=>{
   const l=7000,pit={entry:6600,span:450,official:true},end=50,slip=pitSlip(pit.span);
   const car=(d,pit,state,et=1)=>({samples:[{d,pit,state,et}]});
   const path=(d,flag,state,g=pit)=>pitPathAt(car(d,flag,state),d,l,g,1).path;
   const exiting=car(end+slip/2,false,0,2);
   rememberPitExit(exiting,{et:1,d:48,pit:true},{et:1.2,d:52,pit:false},l);
   const exitingOk=pitPathAt(exiting,end+slip/2,l,pit,2).path;
   const requested=path(6600-slip/2,false,1),ordinary=path(end+slip/2,false,0);
   const lanes=[{xa:-slip,xl0:0,xl1:450,xb:450+slip}];
   const entryTops=[pitPathTop(-slip,lanes,51),pitPathTop(-slip/2,lanes,51),pitPathTop(0,lanes,51)];
   const exitTops=[pitPathTop(450,lanes,51),pitPathTop(450+slip/2,lanes,51),pitPathTop(450+slip,lanes,51)];
   const otherTops=[pitPathTop(-slip,lanes,30),pitPathTop(0,lanes,30),pitPathTop(450+slip,lanes,30)];
   const delayed={samples:[{d:6597,pit:false,state:0,et:1},{d:6603,pit:true,state:2,et:1.2}]};
   const delayedEntry=pitPathAt(delayed,6599,l,pit,1.1).path;
   const lengths=[100,450,900].map(span=>{
     const g={entry:6990,span,official:true},s=pitSlip(span),x=mod(g.entry-s/2,l),y=mod(g.entry+span+s/2,l);
     return {s,entry:path(x,false,2,g),exit:path(y,false,4,g),normal:path(x,false,0,g),outside:path(mod(g.entry+span+s+1,l),false,4,g)};
   });
   return {entry:path(6600-slip/2,false,2),requested,ordinary,exitingOk,exitState:path(end+slip/2,false,4),entryTops,exitTops,otherTops,delayedEntry,lengths,provisional:path(6600-slip/2,false,2,{...pit,provisional:true})};
 });
 const blend=await page.evaluate(()=>{const o={};return [entryBlend(o,false,51,51,0),entryBlend(o,true,51,111,100),entryBlend(o,true,51,111,250),entryBlend(o,true,51,111,400),entryBlend(o,false,51,51,401)];});assert.deepEqual(blend,[51,51,81,111,51]);
assert.equal(pitChecks.entry,true);assert.equal(pitChecks.requested,false);assert.equal(pitChecks.ordinary,false);
 assert.equal(pitChecks.exitingOk,true);assert.equal(pitChecks.exitState,true);assert.equal(pitChecks.delayedEntry,true);assert.equal(pitChecks.provisional,false);
 assert.equal(pitChecks.entryTops[0],51);assert.ok(Math.abs(pitChecks.entryTops[1]-81)<.02);assert.equal(pitChecks.entryTops[2],111);
 assert.equal(pitChecks.exitTops[0],111);assert.ok(Math.abs(pitChecks.exitTops[1]-81)<.02);assert.equal(pitChecks.exitTops[2],51);
 assert.deepEqual(pitChecks.otherTops,[30,111,30]);
 assert.deepEqual(pitChecks.lengths.map(x=>x.s),[50,90,120]);assert.ok(pitChecks.lengths.every(x=>x.entry&&x.exit&&!x.normal&&!x.outside));
 const dotSizes=await page.evaluate(()=>{
   const el=document.createElement('div');el.className='trafficItem other';el.innerHTML='<span class="tag"></span>';document.querySelector('#lane').append(el);
   const normal=parseFloat(getComputedStyle(el.firstChild).width);el.classList.add('leader');const leader=parseFloat(getComputedStyle(el.firstChild).width);el.remove();return {normal,leader};
 });assert.deepEqual(dotSizes,{normal:20,leader:26});
 // Classement : les 3 premiers, puis 3 devant nous, nous, 3 derrière ; la fenêtre glisse en bas du classement.
 const windows=await page.evaluate(()=>{const list=n=>Array.from({length:24},(_,i)=>({i,Us:i===n}));const ids=a=>a.map(r=>r.i);
  return {top:ids(topAndAround(list(3))),middle:ids(topAndAround(list(15))),bottom:ids(topAndAround(list(23))),short:topAndAround(list(3).slice(0,8)).length};});
 assert.deepEqual(windows.top,[0,1,2,3,4,5,6,7,8,9]);assert.deepEqual(windows.middle,[0,1,2,12,13,14,15,16,17,18]);
 assert.deepEqual(windows.bottom,[0,1,2,17,18,19,20,21,22,23]);assert.equal(windows.short,8);
 // Stands gardés : relus pour ce circuit, tracés en trait plein avant toute observation.
 const kept=await page.evaluate(async()=>{const saved=traffic;traffic={...saved,pit:null};pitLocked=null;pitSaved=null;pitFixedEntry=null;pitFixedExit=null;pitEdges.entry.length=pitEdges.exit.length=0;
  const realFetch=window.fetch;window.fetch=async()=>({ok:true,json:async()=>({entry:6700,span:520})});
  loadPits('Spa-Francorchamps',7000,pitTrackKey);await new Promise(r=>setTimeout(r,20));window.fetch=realFetch;
  const pit=pitSpan(7000);pitSaved=null;traffic=saved;return pit;});
 assert.deepEqual(kept,{entry:6700,span:520,official:true,saved:true});
 // Zone limitée : déduite de la vitesse des voitures dans la voie (freinage avant, réaccélération après).
 const zone=await page.evaluate(()=>{const pass=(shift)=>{const s=[];for(let o=0;o<=400;o+=4)s.push([o,o<60+shift?150-1.5*(o-shift):o>340+shift?60+2*(o-340-shift):60+(o%3-1)]);return s;};
  const one=passZone(pass(0),400),zones=[0,3,-4,6,2,1,-2,5,-1,4].map(k=>passZone(pass(k),400));
  return {one,nine:learnPitLimit(zones.slice(0,9)),five:learnPitLimit(zones),apart:learnPitLimit([...zones.slice(0,9),[150,300]]),fallback:pitLimitFor({span:400})};});
 assert.ok(Math.abs(zone.one[0]-60)<=4&&Math.abs(zone.one[1]-340)<=4,JSON.stringify(zone.one));assert.equal(zone.nine,null);assert.ok(Math.abs(zone.five[0]-61)<=4&&Math.abs(zone.five[1]-341)<=4,JSON.stringify(zone.five));assert.equal(zone.apart,null);assert.deepEqual(zone.fallback,[60,340]);
 // Secteurs : géométrie non divisée en tiers, bouclage, code S3=0, limites observées.
 const sectorChecks=await page.evaluate(()=>{
  const saved=boundaries;boundaries=[[0,'ARRIVÉE','finish'],[1200,'S2',''],[4500,'S3','']];
  const geometry=sectorGeometry(7000),pieces=sectorPieces(7000,100,500,geometry);
  const none=sectorPieces(7000,100,500,null);
  observeSector('testA',1,1190,false,1,7000);observeSector('testA',1.2,1210,false,2,7000);
  observeSector('testB',2,1192,false,1,7000);observeSector('testB',2.2,1212,false,2,7000);
  const observed=sectorGeometry(7000)[1];
  sectorSamples.clear();sectorEdges[2].length=sectorEdges[3].length=0;boundaries=saved;
  return {geometry,pieces,none,observed,mapped:[sectorNumber(1),sectorNumber(2),sectorNumber(0),sectorNumber(-1)]};
 });
 assert.deepEqual(sectorChecks.geometry,[0,1200,4500,7000]);assert.deepEqual(sectorChecks.mapped,[1,2,3,null]);
 assert.equal(sectorChecks.pieces[0].sector,3);assert.equal(sectorChecks.pieces[1].sector,1);assert.deepEqual(sectorChecks.none,[]);assert.ok(Math.abs(sectorChecks.observed-1201)<1);
 current.vue.TrackLength=7000;current.vue.LineAt=0;current.vue.Sector1At=1200/7000;current.vue.Sector2At=4500/7000;await page.evaluate(d=>render(d),current);
 traffic.cars=[[3,1000,0,false,1,220],[1,1800,0,false,2,220]];
 await page.waitForFunction(()=>document.querySelector('.sectorBand.active[data-sector="1"]:not([hidden])'));
 assert.equal(await page.locator('.sectorBand[data-sector="2"]:visible').count(),1);
 // Jaune officiel toujours visible, même si l'incident estimé est loin ; préalerte uniquement à 200 m.
 traffic.sectors=[1,0,0];traffic.cars=[[3,1000,0,false,0,220],[1,1400,0,true,0,0],[2,1100,1,true,0,0]];
 await page.waitForFunction(()=>document.querySelector('.trafficItem[data-id="1"].hazard'));
 assert.match(await page.locator('#yellowNotice').textContent(),/JAUNE S1/);
 assert.equal(await page.locator('#yellowBand').isVisible(),false);
 assert.equal(await page.locator('.trafficItem[data-id="2"].hazard').count(),0);
 traffic.dist=1250;traffic.cars=[[3,1250,0,false,0,220],[1,1400,0,true,0,0],[2,1100,1,true,0,0]];
 await page.waitForFunction(()=>document.querySelector('#yellowNotice').textContent.includes('INCIDENT EST.'));
 assert.ok(await page.locator('#yellowBand').isVisible());
 traffic.dist=1450;traffic.cars=[[3,1450,0,false,0,220],[1,1400,0,true,0,0],[2,1100,1,true,0,0]];
 await page.waitForFunction(()=>document.querySelector('#yellowNotice').textContent==='⚑ JAUNE S1'&&document.querySelector('#yellowBand').hidden);
 traffic.sectors=[0,0,0];traffic.cars=[[3,1450,0,false,0,220],[1,1400,0,false,0,0],[2,1100,1,false,0,0]];
 await page.waitForFunction(()=>document.querySelector('#yellowNotice').textContent===''&&!document.querySelector('.trafficItem.hazard'));
 const cycle=page.locator('#rangeCycle');
 for(const label of ['±500 m','±1 km','±2 km','Tour complet']){await cycle.click();assert.equal(await cycle.textContent(),label);}
 await cycle.click();assert.equal(await page.evaluate(()=>localStorage.getItem('pitwallRange')),'500');
 await page.reload();await page.waitForFunction(()=>document.querySelector('#rangeCycle').textContent==='±500 m');
 if(photos)await page.screenshot({path:photos+'/mur-v9-trafic.png'});
 assert.deepEqual(errors,[]);console.log('Mur V9 : trafic fixe, zoom persistant, dimensions, '+sizes.visible+' lignes, navigation, infobulle et 21 configurations OK.');
} finally {await browser.close();}
