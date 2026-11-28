'use strict';

const crypto = require('node:crypto');

const FONT = Object.freeze({
  '0':'111101101101111','1':'010110010010111','2':'111001111100111','3':'111001111001111','4':'101101111001001','5':'111100111001111','6':'111100111101111','7':'111001001001001','8':'111101111101111','9':'111101111001111',
  A:'010101111101101',B:'110101110101110',C:'011100100100011',D:'110101101101110',E:'111100110100111',F:'111100110100100',G:'011100101101011',H:'101101111101101',I:'111010010010111',J:'001001001101010',K:'101101110101101',L:'100100100100111',M:'101111111101101',N:'101111111111101',O:'010101101101010',P:'110101110100100',Q:'010101101111011',R:'110101110101101',S:'011100010001110',T:'111010010010010',U:'101101101101111',V:'101101101101010',W:'101101111111101',X:'101101010101101',Y:'101101010010010',Z:'111001010100111',
  ':':'000010000010000','-':'000000111000000','|':'010010010010010','.':'000000000000010','%':'101001010100101',' ':'000000000000000','?':'110001010000010','_':'000000000000111'
});

function drawOverlay(image, label, nativeImage) {
  const width = image.getSize().width, height = image.getSize().height;
  const bitmap = image.toBitmap();
  const barHeight = Math.min(30, height);
  for (let y = height - barHeight; y < height; y++) for (let x = 0; x < width; x++) {
    const at = (y * width + x) * 4;
    bitmap[at] = 17; bitmap[at + 1] = 12; bitmap[at + 2] = 7; bitmap[at + 3] = 255;
  }
  const scale = Math.max(1, Math.min(Math.floor(barHeight / 8),Math.floor((width-20)/(Math.max(1,String(label).length)*4)))), glyphWidth = 4 * scale;
  let x = 10;
  for (const char of String(label).toUpperCase()) {
    if (x + 3 * scale >= width) break;
    const bits = FONT[char] || FONT['?'];
    for (let gy = 0; gy < 5; gy++) for (let gx = 0; gx < 3; gx++) if (bits[gy * 3 + gx] === '1') {
      for (let sy = 0; sy < scale; sy++) for (let sx = 0; sx < scale; sx++) {
        const px = x + gx * scale + sx, py = height - barHeight + Math.floor((barHeight - 5 * scale) / 2) + gy * scale + sy;
        if (px >= 0 && px < width && py >= 0 && py < height) { const at=(py*width+px)*4;bitmap[at]=191;bitmap[at+1]=246;bitmap[at+2]=255;bitmap[at+3]=255; }
      }
    }
    x += glyphWidth;
  }
  return nativeImage.createFromBitmap(bitmap, { width, height, scaleFactor: 1 });
}

function perceptualHash(image, nativeImage) {
  const scaled = image.resize({ width: 9, height: 8, quality: 'good' }).toBitmap();
  const values=[];
  for(let y=0;y<8;y++)for(let x=0;x<9;x++){const i=(y*9+x)*4;values.push(scaled[i]*0.114+scaled[i+1]*0.587+scaled[i+2]*0.299);}
  let hash=0n,bit=0n;
  for(let y=0;y<8;y++)for(let x=0;x<8;x++){if(values[y*9+x]>values[y*9+x+1])hash|=1n<<bit;bit++;}
  return hash.toString(16).padStart(16,'0');
}

function hamming(left,right) {
  let value=BigInt(`0x${left}`)^BigInt(`0x${right}`),count=0;
  while(value){count+=Number(value&1n);value>>=1n;}
  return count;
}

function wallParts(date,timeZone){
  const parts=Object.fromEntries(new Intl.DateTimeFormat('en-US',{timeZone,hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23',timeZoneName:'short'}).formatToParts(date).map(x=>[x.type,x.value]));
  return `${parts.hour}:${parts.minute}:${parts.second}.${String(date.getMilliseconds()).padStart(3,'0')} ${parts.timeZoneName}`;
}

class BrowserCaptureService {
  constructor({ nativeImage, timeZone=Intl.DateTimeFormat().resolvedOptions().timeZone||'UTC', monotonicNow=()=>Number(process.hrtime.bigint()/1000000n), wallNow=()=>new Date(), windowMs=30_000, maxFramesPerTab=40, maxResponseFrames=8, maxGlobalBytes=32*1024*1024, maxWidth=1280, maxHeight=900, emitEvent=()=>{} }={}) {
    this.nativeImage=nativeImage;this.timeZone=timeZone;this.monotonicNow=monotonicNow;this.wallNow=wallNow;this.windowMs=windowMs;this.maxFramesPerTab=maxFramesPerTab;this.maxResponseFrames=maxResponseFrames;this.maxGlobalBytes=maxGlobalBytes;this.maxWidth=maxWidth;this.maxHeight=maxHeight;this.emitEvent=emitEvent;
    this.buffers=new Map();this.bytes=0;this.sequence=0;
  }

  _key(agentId,tabId){return `${agentId}\0${tabId}`;}
  _buffer(agentId,tabId){const key=this._key(agentId,tabId);let row=this.buffers.get(key);if(!row){row={agentId,tabId,frames:[],samples:[],lastCaptureMono:null,lastCaptureAt:null,lastChangeMono:null,lastActionId:null,lastError:null};this.buffers.set(key,row);}return row;}

  async capture({agentId,tabId,image,url='',pageRevision=0,trigger='baseline',actionId=null,lifeRemainingMs=null,viewport=null}={}){
    const buffer=this._buffer(agentId,tabId),nowMono=this.monotonicNow(),date=this.wallNow(),iso=date.toISOString(),size=image?.getSize?.();
    if(!image||image.isEmpty?.())throw new Error('VISUAL_BUFFER_UNAVAILABLE');
    buffer.lastCaptureMono=nowMono;buffer.lastCaptureAt=iso;buffer.lastError=null;
    const scale=Math.min(1,this.maxWidth/size.width,this.maxHeight/size.height),reduced=image.resize({width:Math.max(1,Math.round(size.width*scale)),height:Math.max(1,Math.round(size.height*scale)),quality:'good'});
    const hash=perceptualHash(reduced,this.nativeImage),previous=buffer.frames.at(-1),unique=previous&&hamming(previous.perceptual_hash,hash)<=3;
    if(unique){
      previous.unchanged_through_utc=iso;previous.unchanged_through_local=wallParts(date,this.timeZone);previous.unchanged_through_monotonic_ms=nowMono;
      buffer.samples.push({at:iso,monotonic_ms:nowMono,trigger,action_id:actionId,frame_id:previous.frame_id,unchanged:true});
      this._pruneAll(nowMono);this.emitEvent('browser.frame_captured',{agentId,tabId,frameId:previous.frame_id,at:iso,trigger,deduplicated:true});
      return this.describe(buffer,previous,nowMono);
    }
    const frameId=`B-${String(++this.sequence).padStart(8,'0')}`,local=wallParts(date,this.timeZone),life=lifeRemainingMs==null?'LIFE N/A':`LIFE ${this._life(lifeRemainingMs)}`;
    const stamped=drawOverlay(reduced,`${local} | ${life} | ${frameId}`,this.nativeImage),png=stamped.toJPEG(72),digest=crypto.createHash('sha256').update(png).digest('hex');
    const frame={frame_id:frameId,agent_id:agentId,tab_id:tabId,captured_at_utc:iso,captured_at_local:local,monotonic_ms:nowMono,url:String(url).slice(0,2048),page_revision:Number(pageRevision)||0,viewport_width:viewport?.width||size.width,viewport_height:viewport?.height||size.height,image:png,perceptual_hash:hash,sha256:digest,trigger,action_id:actionId,bytes:png.length,unchanged_through_utc:iso,unchanged_through_local:local,unchanged_through_monotonic_ms:nowMono};
    buffer.frames.push(frame);buffer.samples.push({at:iso,monotonic_ms:nowMono,trigger,action_id:actionId,frame_id:frameId,unchanged:false});buffer.lastChangeMono=nowMono;this.bytes+=png.length;
    this._pruneAll(nowMono);this._enforceGlobalLimit();
    this.emitEvent('browser.frame_captured',{agentId,tabId,frameId,at:iso,trigger,deduplicated:false,bytes:png.length});
    if(previous){const changed=hamming(previous.perceptual_hash,hash);if(changed>8)this.emitEvent('browser.visual_change',{agentId,tabId,frameId,previousFrameId:previous.frame_id,at:iso,differenceBits:changed});}
    return this.describe(buffer,frame,this.monotonicNow());
  }

  _life(ms){const seconds=Math.max(0,Math.ceil(ms/1000));return `${String(Math.floor(seconds/60)).padStart(2,'0')}:${String(seconds%60).padStart(2,'0')}`;}
  _prune(buffer,now=this.monotonicNow()){
    const min=now-this.windowMs;buffer.frames=buffer.frames.filter(frame=>{if(frame.monotonic_ms<min||buffer.frames.indexOf(frame)>=this.maxFramesPerTab){this.bytes=Math.max(0,this.bytes-frame.bytes);return false;}return true;});
    const keep=new Set(buffer.frames.map(frame=>frame.frame_id));buffer.samples=buffer.samples.filter(sample=>keep.has(sample.frame_id)).slice(-600);
  }
  _pruneAll(now=this.monotonicNow()){for(const buffer of this.buffers.values())this._prune(buffer,now);}
  _enforceGlobalLimit(){
    if(this.bytes<=this.maxGlobalBytes)return;
    const candidates=[...this.buffers.values()].flatMap(buffer=>buffer.frames.map(frame=>({buffer,frame}))).sort((a,b)=>a.frame.monotonic_ms-b.frame.monotonic_ms);
    for(const {buffer,frame} of candidates){if(this.bytes<=this.maxGlobalBytes)break;buffer.frames=buffer.frames.filter(item=>item!==frame);this.bytes=Math.max(0,this.bytes-frame.bytes);buffer.samples=buffer.samples.filter(item=>item.frame_id!==frame.frame_id);}
  }
  describe(buffer,frame,now=this.monotonicNow()){
    const frameAgeMs=Math.max(0,now-frame.monotonic_ms),stateAgeMs=Math.max(0,now-(buffer.lastCaptureMono??frame.unchanged_through_monotonic_ms));
    return {frame_id:frame.frame_id,agent_id:frame.agent_id,tab_id:frame.tab_id,captured_at_utc:frame.captured_at_utc,captured_at_local:frame.captured_at_local,unchanged_through_utc:frame.unchanged_through_utc,monotonic_ms:frame.monotonic_ms,url:frame.url,page_revision:frame.page_revision,viewport_width:frame.viewport_width,viewport_height:frame.viewport_height,perceptual_hash:frame.perceptual_hash,sha256:frame.sha256,trigger:frame.trigger,action_id:frame.action_id,frame_age_ms:frameAgeMs,visual_state_age_ms:stateAgeMs,visually_unchanged_through:frame.unchanged_through_local,stale:stateAgeMs>5000,bytes:frame.bytes};
  }
  state(agentId,tabId){const buffer=this.buffers.get(this._key(agentId,tabId));if(!buffer)return {frame_count:0,buffer_seconds:0,last_capture_at:null,last_change_age_ms:null,newest_frame_age_ms:null,stale:true,memory_bytes:0};const now=this.monotonicNow(),frames=buffer.frames;return {frame_count:frames.length,buffer_seconds:frames.length?Math.min(this.windowMs,now-frames[0].monotonic_ms)/1000:0,last_capture_at:buffer.lastCaptureAt,last_change_age_ms:buffer.lastChangeMono==null?null:Math.max(0,now-buffer.lastChangeMono),newest_frame_age_ms:buffer.lastCaptureMono==null?null:Math.max(0,now-buffer.lastCaptureMono),stale:buffer.lastCaptureMono==null||now-buffer.lastCaptureMono>5000,memory_bytes:frames.reduce((sum,frame)=>sum+frame.bytes,0),last_error:buffer.lastError||null};}

  recent({agentId,tabId,windowSeconds=8,maxFrames=6,aroundActionId=null,includeImages=true}={}){
    const buffer=this.buffers.get(this._key(agentId,tabId));if(!buffer)return {frames:[],samples:[],state:this.state(agentId,tabId)};
    const now=this.monotonicNow(),window=Math.max(0,Math.min(this.windowMs,Number(windowSeconds)*1000||8000)),limit=Math.max(1,Math.min(this.maxResponseFrames,Number(maxFrames)||6)),min=now-window;
    let candidates=buffer.frames.filter(frame=>frame.monotonic_ms>=min);
    if(aroundActionId)candidates=candidates.filter(frame=>frame.action_id===aroundActionId||buffer.samples.some(sample=>sample.action_id===aroundActionId&&sample.frame_id===frame.frame_id));
    else if(!candidates.length&&buffer.frames.length)candidates=buffer.frames.slice(-1);
    const chosen=new Map(),add=frame=>{if(frame)chosen.set(frame.frame_id,frame);};
    add(candidates[0]);
    for(const frame of candidates)if(frame.trigger==='before_action'||frame.trigger==='after_action'||frame.trigger==='navigation'||frame.trigger==='page_loaded')add(frame);
    for(let i=1;i<candidates.length;i++)if(hamming(candidates[i-1].perceptual_hash,candidates[i].perceptual_hash)>8)add(candidates[i]);
    add(candidates.at(-1));
    let frames=[...chosen.values()].sort((a,b)=>a.monotonic_ms-b.monotonic_ms);
    if(frames.length>limit){const selected=[];for(let i=0;i<limit;i++){const index=Math.round(i*(frames.length-1)/(limit-1||1));if(!selected.includes(frames[index]))selected.push(frames[index]);}frames=selected;}
    return {frames:frames.map(frame=>({...this.describe(buffer,frame,now),...(includeImages?{image_data_url:`data:image/jpeg;base64,${frame.image.toString('base64')}`}:{})})),samples:buffer.samples.filter(sample=>sample.monotonic_ms>=min).slice(-100),state:this.state(agentId,tabId)};
  }

  getImageDataUrl(agentId,tabId,frameId){const buffer=this.buffers.get(this._key(agentId,tabId));const frame=buffer?.frames.find(item=>item.frame_id===frameId);return frame?`data:image/jpeg;base64,${frame.image.toString('base64')}`:null;}
  getStoredFrame(agentId,tabId,frameId){const buffer=this.buffers.get(this._key(agentId,tabId));return buffer?.frames.find(item=>item.frame_id===frameId)||null;}
  getFrame(agentId,tabId,frameId){const buffer=this.buffers.get(this._key(agentId,tabId));const frame=buffer?.frames.find(item=>item.frame_id===frameId);return frame?{...this.describe(buffer,frame),image_data_url:this.getImageDataUrl(agentId,tabId,frameId)}:null;}
  getThumbnail(agentId,tabId,{width=360,quality=45}={}){const buffer=this.buffers.get(this._key(agentId,tabId)),frame=buffer?.frames.at(-1);if(!buffer||!frame)return null;const image=this.nativeImage.createFromBuffer(frame.image),size=image.getSize(),scale=Math.min(1,Math.max(1,width)/size.width),thumb=image.resize({width:Math.max(1,Math.round(size.width*scale)),height:Math.max(1,Math.round(size.height*scale)),quality:'good'}).toJPEG(Math.max(25,Math.min(65,quality)));return {...this.describe(buffer,frame),image_data_url:`data:image/jpeg;base64,${thumb.toString('base64')}`};}

  clearTab(agentId,tabId){const key=this._key(agentId,tabId),buffer=this.buffers.get(key);if(!buffer)return false;for(const frame of buffer.frames)this.bytes=Math.max(0,this.bytes-frame.bytes);this.buffers.delete(key);return true;}
  clearAgent(agentId){for(const key of [...this.buffers.keys()])if(key.startsWith(`${agentId}\0`)){const tabId=key.slice(agentId.length+1);this.clearTab(agentId,tabId);}}
  clearAll(){this.buffers.clear();this.bytes=0;}
  get memoryBytes(){return this.bytes;}
}

module.exports={BrowserCaptureService,perceptualHash,hamming,drawOverlay};
