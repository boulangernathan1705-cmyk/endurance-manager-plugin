import assert from 'node:assert/strict';
import '../src/ecran/layout-engine.js';
const E=globalThis.EMLayout,canvas={width:1920,height:1080},min={w:40,h:24},r={x:100,y:100,w:300,h:180};
const run=(dx,dy,extra={})=>E.manipulate(r,dx,dy,{canvas,min,threshold:8,spacing:4,...extra});
assert.deepEqual(E.convert(E.convert(r,canvas,{width:1000,height:600}),{width:1000,height:600},canvas),r);
let o=run(95,2,{targets:[{x:500,y:100,w:300,h:180}]});assert.equal(o.rect.x,196);assert.equal(o.rect.y,100);assert.ok(o.guides.some(g=>g.kind==='gap'));
o=run(95,2,{targets:[{x:500,y:100,w:300,h:180}],free:true});assert.equal(o.rect.x,195);assert.equal(o.rect.y,102);
o=run(13,13,{magnet:false,grid:true,step:20,threshold:2});assert.equal(o.rect.x,120);assert.equal(o.rect.y,120);
for(const h of ['nw','n','ne','w','e','sw','s','se']){
 const a=run(20,15,{handle:h,magnet:false}).rect;
 if(h.includes('w'))assert.equal(a.x+a.w,r.x+r.w);
 if(h.includes('n'))assert.equal(a.y+a.h,r.y+r.h);
 if(!h.includes('w'))assert.equal(a.x,r.x);
 if(!h.includes('n'))assert.equal(a.y,r.y);
 if(!h.includes('w')&&!h.includes('e'))assert.equal(a.w,r.w);
 if(!h.includes('n')&&!h.includes('s'))assert.equal(a.h,r.h);
}
o=run(30,10,{handle:'se',ratio:true,magnet:false});assert.ok(Math.abs(o.rect.w/o.rect.h-r.w/r.h)<1e-8);
o=run(-1000,-1000,{magnet:false});assert.equal(o.rect.x,0);assert.equal(o.rect.y,0);
o=run(1000,1000,{handle:'nw',magnet:false});assert.equal(o.rect.w,min.w);assert.equal(o.rect.h,min.h);
o=E.manipulate({x:350,y:100,w:100,h:180},3,0,{canvas,min,targets:[{x:100,y:100,w:100,h:180},{x:600,y:100,w:100,h:180}],threshold:8});assert.equal(o.rect.x,350);assert.ok(o.guides.some(g=>g.kind==='equal'));
console.log('OK layout geometry: conversion, magnets, grid, eight handles, equal spacing, bounds');
