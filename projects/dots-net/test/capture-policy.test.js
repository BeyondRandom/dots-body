'use strict';
const test=require('node:test'),assert=require('node:assert/strict'),fs=require('node:fs'),os=require('node:os'),path=require('node:path');
const {CapturePolicy}=require('../src/capture-policy'),{TabFrames}=require('../src/tab-frames');
test('shared settings, scoped/tab precedence, expiry and bounded cache counts',()=>{
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'dots-policy-'));let now=100000;const file=path.join(dir,'policy.json'),write=d=>fs.writeFileSync(file,JSON.stringify(d));
 try{const p=new CapturePolicy({file,now:()=>now});assert.equal(p.effective('a').interval_ms,500);
 write({version:1,defaults:{interval_ms:500,retention_seconds:300,max_edge:1600},overrides:[{scope:'browser',values:{interval_ms:1000}},{scope:'tab',tab_id:'a',expires_utc:new Date(now+1000).toISOString(),values:{interval_ms:250,max_edge:1280}}]});now+=250;
 assert.equal(p.effective('a').interval_ms,250);assert.equal(p.effective('b').interval_ms,1000);assert.equal(p.effective('a').max_edge,1280);
 const frames=new TabFrames({maxBytes:10000,now:()=>now});frames.policy=id=>p.effective(id);for(let i=0;i<1201;i++)frames.add('a',Buffer.alloc(1),{width:1,height:1},now);assert.equal(frames.list('a').length,1200); // five minutes at 250ms, rather than old600 cap
 now+=1100;assert.equal(p.effective('a').interval_ms,1000);assert.equal(p.effective('a').max_edge,1600);assert.equal(frames.list('a').length,1200) // expiry must not discard fast-cadence history before its age limit;
 write({version:1,defaults:{interval_ms:1},overrides:[]});now+=250;assert.equal(p.effective('b').interval_ms,1000);assert.match(p.error,/Invalid capture values/);
 }finally{fs.rmSync(dir,{recursive:true,force:true});}
});
