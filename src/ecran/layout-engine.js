/* EM — shared layout geometry, independent of telemetry, DOM and widget renderers. */
(function(root){
'use strict';
const clamp=(v,min,max)=>Math.max(min,Math.min(max,v));
const finite=v=>typeof v==='number'&&Number.isFinite(v);
function rect(r){return {x:r.x,y:r.y,w:r.w,h:r.h}}
function convert(r,from,to){return {x:r.x*to.width/from.width,y:r.y*to.height/from.height,w:r.w*to.width/from.width,h:r.h*to.height/from.height}}
function bounded(r,canvas,min={w:1,h:1}){
 const w=clamp(r.w,min.w,canvas.width),h=clamp(r.h,min.h,canvas.height);
 return {x:clamp(r.x,0,canvas.width-w),y:clamp(r.y,0,canvas.height-h),w,h};
}
function union(rs){const x=Math.min(...rs.map(r=>r.x)),y=Math.min(...rs.map(r=>r.y));return {x,y,w:Math.max(...rs.map(r=>r.x+r.w))-x,h:Math.max(...rs.map(r=>r.y+r.h))-y}}
function rawRect(r,dx,dy,handle,canvas,min,ratio=false){
 if(!handle)return bounded({...r,x:r.x+dx,y:r.y+dy},canvas,min);
 let l=r.x,t=r.y,rr=r.x+r.w,b=r.y+r.h;
 if(handle.includes('w'))l=clamp(l+dx,0,rr-min.w);
 if(handle.includes('e'))rr=clamp(rr+dx,l+min.w,canvas.width);
 if(handle.includes('n'))t=clamp(t+dy,0,b-min.h);
 if(handle.includes('s'))b=clamp(b+dy,t+min.h,canvas.height);
 if(ratio&&handle.length===2){
  const maxW=handle.includes('w')?r.x+r.w:canvas.width-r.x,maxH=handle.includes('n')?r.y+r.h:canvas.height-r.y;
  const f=clamp(Math.abs(dx/r.w)>=Math.abs(dy/r.h)?(rr-l)/r.w:(b-t)/r.h,Math.max(min.w/r.w,min.h/r.h),Math.min(maxW/r.w,maxH/r.h));
  if(handle.includes('w'))l=rr-r.w*f;else rr=l+r.w*f;
  if(handle.includes('n'))t=b-r.h*f;else b=t+r.h*f;
 }
 return {x:l,y:t,w:rr-l,h:b-t};
}
function manipulate(r,dx,dy,opts){
 const {canvas,min={w:1,h:1},handle='',targets=[],threshold=8,spacing=4,step=1,grid=false,magnet=true,free=false,ratio=false}=opts;
 let out=rawRect(r,dx,dy,handle,canvas,min,ratio);const guides=[];
 for(const axis of ['x','y']){
  const dim=axis==='x'?'w':'h',other=axis==='x'?'y':'x',od=axis==='x'?'h':'w',limit=canvas[axis==='x'?'width':'height'];
  const lo=axis==='x'?'w':'n',hi=axis==='x'?'e':'s',edge=handle.includes(lo)?'lo':handle.includes(hi)?'hi':null;
  if(handle&&!edge)continue;
  // With aspect lock preserve ratio; no independent axis snaps.
  if(ratio&&handle.length===2)continue;
  const start=out[axis],size=out[dim],anchors=edge==='lo'?[0]:edge==='hi'?[1]:[0,.5,1];
  const candidates=[];
  function offer(a,value,kind,ref=null){const delta=value-(start+a*size);if(kind!=='grid'&&Math.abs(delta)>threshold)return;
   if(handle){const ns=size+(edge==='lo'?-delta:delta);if(ns<min[dim]-1e-7||start+(edge==='lo'?delta:0)<-1e-7||start+size+(edge==='hi'?delta:0)>limit+1e-7)return;}
   else if(start+delta< -1e-7||start+delta+size>limit+1e-7)return;
   candidates.push({delta,axis,value,kind,ref});
  }
  if(magnet&&!free){
   for(const a of anchors)for(const p of [0,.5,1])if(a===p)offer(a,limit*p,'canvas');
   for(const t of targets){
    if(![t.x,t.y,t.w,t.h].every(finite))continue;
    for(const a of anchors){
     // Align corresponding centres/edges; opposite edges touch with the chosen spacing.
     for(const p of [0,.5,1])if(a===p||edge)offer(a,t[axis]+p*t[dim],'align',t);
     const near=out[other]<t[other]+t[od]+threshold&&out[other]+out[od]>t[other]-threshold;
     if(near&&a===0)offer(a,t[axis]+t[dim]+spacing,'gap',t);
     if(near&&a===1)offer(a,t[axis]-spacing,'gap',t);
     if(edge)offer(a,edge==='lo'?start+size-t[dim]:start+t[dim],'size',t);
    }
   }
   if(!handle){
    const peers=targets.filter(t=>out[other]<t[other]+t[od]&&out[other]+out[od]>t[other]);
    const before=peers.filter(t=>t[axis]+t[dim]<=start+threshold).sort((a,b)=>b[axis]+b[dim]-a[axis]-a[dim])[0];
    const after=peers.filter(t=>t[axis]>=start+size-threshold).sort((a,b)=>a[axis]-b[axis])[0];
    if(before&&after&&after[axis]-(before[axis]+before[dim])>=size)offer(.5,(before[axis]+before[dim]+after[axis])/2,'equal',[before,after]);
   }
  }
  candidates.sort((a,b)=>Math.abs(a.delta)-Math.abs(b.delta)||(['gap','equal','align','size','canvas'].indexOf(a.kind)-['gap','equal','align','size','canvas'].indexOf(b.kind)));
  let hit=candidates[0];
  if(!hit&&grid&&!free){const a=edge==='hi'?1:0,v=start+a*size;offer(a,Math.round(v/step)*step,'grid');hit=candidates[0]}
  if(hit){if(edge==='lo'){out[axis]+=hit.delta;out[dim]-=hit.delta}else if(edge==='hi')out[dim]+=hit.delta;else out[axis]+=hit.delta;if(hit.kind!=='grid')guides.push(hit)}
 }
 return {rect:bounded(out,canvas,min),guides};
}
root.EMLayout=Object.freeze({rect,convert,bounded,union,manipulate});
})(typeof globalThis!=='undefined'?globalThis:this);
