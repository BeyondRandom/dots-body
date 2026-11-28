'use strict';
const fs=require('node:fs'),path=require('node:path'),os=require('node:os');
const DEFAULTS={interval_ms:500,retention_seconds:300,max_edge:1600};
class CapturePolicy{
 constructor({file=path.join(os.homedir(),'.dots-screen','capture-policy.json'),now=()=>Date.now()}={}){this.file=file;this.now=now;this.nextRead=0;this.document={defaults:{...DEFAULTS},overrides:[]};}
 read(){if(this.now()<this.nextRead)return;this.nextRead=this.now()+200;try{const stat=fs.statSync(this.file);if(stat.size>65536)throw Error('Capture policy exceeds limit');const d=JSON.parse(fs.readFileSync(this.file,'utf8').replace(/^\uFEFF/,''));if(d.version!==1||!Array.isArray(d.overrides)||d.overrides.length>100)throw Error('Invalid capture policy');for(const v of [d.defaults,...d.overrides.map(e=>e.values)])for(const [k,n]of Object.entries(v)){if(!Object.hasOwn(DEFAULTS,k)||!Number.isInteger(n)||k==='interval_ms'&&(n<250||n>5000)||k==='retention_seconds'&&![10,60,300].includes(n)||k==='max_edge'&&![1280,1600,1920].includes(n))throw Error('Invalid capture values');}this.document=d;this.error=null;}catch(e){if(e.code!=='ENOENT')this.error=e.message;}}
 effective(tab){this.read();const value={...DEFAULTS,...this.document.defaults};const entries=this.document.overrides.filter(e=>(e.scope==='browser'||e.scope==='tab'&&e.tab_id===tab)&&(!e.expires_utc||Date.parse(e.expires_utc)>this.now())).sort((a,b)=>(a.scope==='tab')-(b.scope==='tab'));for(const e of entries)Object.assign(value,e.values);return value;}
}
module.exports={CapturePolicy,DEFAULTS};
