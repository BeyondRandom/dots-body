'use strict';
const {randomUUID}=require('node:crypto');
// Originals are memory-only. Both age and byte/count limits are hard ceilings.
class TabFrames{
 constructor({maxBytes=192*1024*1024,maxPerTab=600,ttl=300000,now=()=>Date.now()}={}){Object.assign(this,{maxBytes,maxPerTab,ttl,now});this.frames=new Map();this.bytes=0;this.policy=null;this.capacityIntervals=new Map();}
 delete(id){const f=this.frames.get(id);if(f){this.bytes-=f.png.length;this.frames.delete(id);}}
 prune(){
  const counts=new Map(),policies=new Map(),now=this.now();
  for(const f of [...this.frames.values()].reverse()){
   const count=(counts.get(f.tab_id)||0)+1;counts.set(f.tab_id,count);
   if(!policies.has(f.tab_id)){const value=this.policy?.(f.tab_id);policies.set(f.tab_id,value);if(value)this.capacityIntervals.set(f.tab_id,Math.min(this.capacityIntervals.get(f.tab_id)||value.interval_ms,value.interval_ms));}
   const policy=policies.get(f.tab_id),ttl=policy?policy.retention_seconds*1000:this.ttl,capacity=policy?Math.ceil(ttl/this.capacityIntervals.get(f.tab_id)):this.maxPerTab;
   if(now-f.time>ttl||count>capacity)this.delete(f.image_id);
  }
  for(const id of this.frames.keys()){if(this.bytes<=this.maxBytes)break;this.delete(id);}
 }
 add(tab_id,png,size,started,extra={}){const f={...extra,image_id:randomUUID(),tab_id,png,width:size.width,height:size.height,time:started,capturedUtc:new Date(started).toISOString(),completedUtc:new Date(this.now()).toISOString()};this.frames.set(f.image_id,f);this.bytes+=png.length;this.prune();return f;}
 list(tab_id){this.prune();return [...this.frames.values()].filter(f=>f.tab_id===tab_id);}
 get(id){this.prune();return this.frames.get(id);}
 clear(tab_id){this.capacityIntervals.delete(tab_id);for(const [id,f]of this.frames)if(f.tab_id===tab_id)this.delete(id);}
 state(tab_id){const rows=this.list(tab_id),last=rows.at(-1);return{frame_count:rows.length,oldestUtc:rows[0]?.capturedUtc||null,newestUtc:last?.capturedUtc||null,newest_age_ms:last?Math.max(0,this.now()-last.time):null,bytes:rows.reduce((n,f)=>n+f.png.length,0)};}
}
module.exports={TabFrames};
