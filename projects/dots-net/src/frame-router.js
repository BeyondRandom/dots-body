'use strict';
const {randomUUID}=require('node:crypto');
function fail(code,message=code){const e=Error(message);e.code=code;throw e;}
// Electron's flattened CDP session transport stays within this owned tab.
class FrameRouter{
 constructor(wc,send,invalidate){this.wc=wc;this.send=send;this.invalidate=invalidate;this.reset();wc.debugger.on('message',(_e,m,p,s)=>this.message(m,p,s||''));wc.debugger.on('detach',()=>this.reset());}
 reset(){this.sessions=new Map([['',{ready:null,error:null}]]);this.contexts=new Map();this.scopes=new Map();this.root=null;}
 async initialize(session=''){
  let row=this.sessions.get(session);if(!row){row={};this.sessions.set(session,row);}if(row.error){row.ready=null;row.error=null;}if(row.ready)return row.ready;
  row.ready=(async()=>{for(const domain of ['Runtime','Page','DOM','Accessibility'])await this.send(`${domain}.enable`,{},session);await this.send('Page.setInterceptFileChooserDialog',{enabled:true},session);await this.send('Target.setAutoAttach',{autoAttach:true,waitForDebuggerOnStart:false,flatten:true,filter:[{type:'iframe',exclude:false},{exclude:true}]},session);})().catch(e=>{row.error=e.message;throw e;});row.ready.catch(()=>{});return row.ready;
 }
 message(method,p,session){
  if(method==='Target.attachedToTarget'&&p.targetInfo.type==='iframe'){if(this.sessions.size>=64){this.send('Target.detachFromTarget',{sessionId:p.sessionId},session).catch(()=>{});return;}this.sessions.set(p.sessionId,{target:p.targetInfo.targetId});void this.initialize(p.sessionId).catch(()=>{});this.invalidate();}
  if(method==='Target.detachedFromTarget'){this.sessions.delete(p.sessionId);for(const [key,c]of this.contexts)if(c.session===p.sessionId)this.contexts.delete(key);this.invalidate();}
  if(method==='Runtime.executionContextCreated'&&p.context.auxData?.isDefault){const c=p.context;this.contexts.set(`${session}:${c.auxData.frameId}`,{session,contextId:c.id,uniqueId:c.uniqueId||String(c.id),frameId:c.auxData.frameId});}
  if(method==='Runtime.executionContextDestroyed'){for(const scope of this.scopes.values())if(scope.session===session&&scope.contextId===p.executionContextId){scope.contextId=null;scope.available=false;}for(const [key,c]of this.contexts)if(c.session===session&&c.contextId===p.executionContextId)this.contexts.delete(key);this.invalidate();}
  if(method==='Runtime.executionContextsCleared'){for(const [key,c]of this.contexts)if(c.session===session)this.contexts.delete(key);this.invalidate();}
  if(['Page.frameNavigated','Page.frameDetached'].includes(method))this.invalidate();
 }
 async sync(){
  await this.initialize();for(let i=0;i<3;i++){const rows=[...this.sessions.values()];await Promise.allSettled(rows.map(x=>x.ready));if(rows.length===this.sessions.size)break;}
  const descriptions=new Map();
  for(const [session,row]of this.sessions){if(row.error)continue;try{const tree=(await this.send('Page.getFrameTree',{},session)).frameTree;const walk=node=>{if(!node)return;const old=descriptions.get(node.frame.id);if(!old||session==='')descriptions.set(node.frame.id,node.frame);for(const child of node.childFrames||[])walk(child);};walk(tree);if(!session)this.root=tree.frame.id;}catch(error){row.error=error.message;}}
  this.totalFrames=descriptions.size;const current=new Map();
  for(const f of [...descriptions.values()].slice(0,64)){
   const candidates=[...this.contexts.values()].filter(c=>c.frameId===f.id&&this.sessions.has(c.session));const context=candidates.find(c=>c.session!=='')||candidates[0];const signature=`${f.loaderId}:${context?.session}:${context?.uniqueId}`;const previous=this.scopes.get(f.id);let isolated=previous?.signature===signature?previous.contextId:null;if(context&&!isolated){try{isolated=(await this.send('Page.createIsolatedWorld',{frameId:f.id,worldName:'dots-body-dom-v1'},context.session)).executionContextId;}catch{}}const scope={...context,frameId:f.id,parentId:f.parentId||null,url:f.url,name:f.name||'',loaderId:f.loaderId,signature,contextId:isolated,token:previous?.signature===signature?previous.token:'f-'+randomUUID(),available:!!context&&!!isolated};current.set(f.id,scope);
  }
  this.scopes=current;return this.metadata();
 }
 metadata(){return [...this.scopes.values()].map(s=>({frame_id:s.token,parent_frame_id:this.scopes.get(s.parentId)?.token||null,main:s.frameId===this.root,url:String(s.url).slice(0,2048),name:String(s.name).slice(0,256),available:s.available,process_scope:s.session?'out_of_process':'tab_renderer',observe:{tool:'browser_observe',arguments:{frame_id:s.token}}}));}
 scope(token){const s=token?[...this.scopes.values()].find(x=>x.token===token):this.scopes.get(this.root);if(!s)fail('FRAME_EXPIRED','List frames and observe a current exact frame.');if(!s.available)fail('FRAME_NOT_READY','Frame context is not ready; wait for loading and list frames again.');return s;}
 async evaluate(scope,expression){const result=await this.send('Runtime.evaluate',{expression,contextId:scope.contextId,returnByValue:true,awaitPromise:true},scope.session);if(result.exceptionDetails)fail('FRAME_READ_FAILED',result.exceptionDetails.text);return result.result.value;}
 async call(scope,objectId,fn,args=[]){const r=await this.send('Runtime.callFunctionOn',{objectId,functionDeclaration:fn,arguments:args.map(value=>({value})),returnByValue:true,awaitPromise:true},scope.session);if(r.exceptionDetails)fail('ELEMENT_ACTION_FAILED',r.exceptionDetails.text);return r.result.value;}
 async resolve(scope,backendNodeId){return(await this.send('DOM.resolveNode',{backendNodeId,executionContextId:scope.contextId},scope.session)).object?.objectId;}
 release(scope,objectId){if(objectId&&!this.wc.isDestroyed())try{this.wc.debugger.sendCommand('Runtime.releaseObject',{objectId},scope.session||undefined).catch(()=>{});}catch{}}
 async ownerActive(child,parent){const owner=await this.send('DOM.getFrameOwner',{frameId:child.frameId},parent.session),objectId=await this.resolve(parent,owner.backendNodeId);if(!objectId)return false;try{return await this.call(parent,objectId,`function(){let node=this;while(node){const root=node.getRootNode();if(root.activeElement!==node)return false;node=root.host;}return true;}`);}finally{await this.release(parent,objectId);}}
 async focusIsWithin(scope){
  if(this.totalFrames>this.scopes.size)return false;
  if(!await this.evaluate(scope,"(()=>{let node=document.activeElement;while(node?.shadowRoot?.activeElement)node=node.shadowRoot.activeElement;return !['IFRAME','FRAME','EMBED','OBJECT'].includes(node?.tagName)})()"))return false;
  for(const child of this.scopes.values())if(child.parentId===scope.frameId&&await this.ownerActive(child,scope))return false;
  let child=scope;for(let depth=0;child.parentId;depth++){if(depth>=16)return false;const parent=this.scopes.get(child.parentId);if(!parent||!await this.ownerActive(child,parent))return false;child=parent;}return true;
 }
 async point(scope,x,y){
  let child=scope;for(let depth=0;child.parentId;depth++){
   if(depth>=16)fail('FRAME_DEPTH_LIMIT');const parent=this.scopes.get(child.parentId);if(!parent?.available)fail('FRAME_EXPIRED');
   const owner=await this.send('DOM.getFrameOwner',{frameId:child.frameId},parent.session),objectId=await this.resolve(parent,owner.backendNodeId);if(!objectId)fail('FRAME_EXPIRED');
   try{const box=await this.call(parent,objectId,ownerBox);const viewport=await this.evaluate(child,'({width:innerWidth,height:innerHeight})');
   if(!box.ok||viewport.width<=0||viewport.height<=0)fail('FRAME_NOT_ACTIONABLE','Containing iframe is hidden or has an unsupported transform.');
   x=box.x+(box.left+x*box.contentWidth/viewport.width)*box.scaleX;y=box.y+(box.top+y*box.contentHeight/viewport.height)*box.scaleY;
   if(!await this.call(parent,objectId,ownerHit,[x,y]))fail('TARGET_NOT_ACTIONABLE','A containing frame is outside the viewport, clipped or covered.');child=parent;}finally{await this.release(parent,objectId);}
  }
  return{x,y};
 }
}
function composedHit(element,x,y){let node=element;while(node){const root=node.getRootNode(),hit=root.elementFromPoint?.(x,y);if(!hit||hit!==node&&!node.contains(hit))return false;node=root.host;}return true;}
const hitSource=composedHit.toString();
const nodeBox=`function(scroll=true){if(!this.isConnected||this.ownerDocument!==document)return {ok:false};if(scroll)this.scrollIntoView({block:'center',inline:'center',behavior:'instant'});const r=this.getBoundingClientRect(),s=getComputedStyle(this),x=r.left+r.width/2,y=r.top+r.height/2;return{ok:r.width>0&&r.height>0&&s.visibility!=='hidden'&&s.display!=='none'&&Number(s.opacity)>0&&!this.disabled&&x>=0&&y>=0&&x<innerWidth&&y<innerHeight&&(${hitSource})(this,x,y),x,y,type:this.type,tag:this.tagName,name:this.getAttribute('aria-label')||this.name||'',password:this.type==='password'};}`;
const ownerBox=`function(){this.scrollIntoView({block:'nearest',inline:'nearest',behavior:'instant'});let aligned=true,node=this;while(node){const style=getComputedStyle(node),matrix=new DOMMatrixReadOnly(style.transform==='none'?undefined:style.transform);if(style.perspective!=='none'||style.rotate&&style.rotate!=='none'&&style.rotate!=='0deg'||style.scale&&style.scale!=='none'&&style.scale.split(' ').some(value=>Number(value)<=0)||!matrix.is2D||matrix.a<=0||matrix.d<=0||Math.abs(matrix.b)>.00001||Math.abs(matrix.c)>.00001){aligned=false;break;}node=node.parentElement||node.getRootNode().host;}const r=this.getBoundingClientRect(),s=getComputedStyle(this),pl=parseFloat(s.paddingLeft)||0,pr=parseFloat(s.paddingRight)||0,pt=parseFloat(s.paddingTop)||0,pb=parseFloat(s.paddingBottom)||0,bl=parseFloat(s.borderLeftWidth)||0,br=parseFloat(s.borderRightWidth)||0,bt=parseFloat(s.borderTopWidth)||0,bb=parseFloat(s.borderBottomWidth)||0,borderBox=s.boxSizing==='border-box',bw=parseFloat(s.width)+(borderBox?0:pl+pr+bl+br),bh=parseFloat(s.height)+(borderBox?0:pt+pb+bt+bb);return{ok:this.isConnected&&r.width>0&&r.height>0&&this.offsetWidth>0&&this.offsetHeight>0&&s.visibility!=='hidden'&&s.display!=='none'&&Number(s.opacity)>0&&aligned,x:r.left,y:r.top,left:bl+pl,top:bt+pt,contentWidth:bw-bl-br-pl-pr,contentHeight:bh-bt-bb-pt-pb,scaleX:r.width/bw,scaleY:r.height/bh};}`;
const ownerHit=`function(x,y){return x>=0&&y>=0&&x<innerWidth&&y<innerHeight&&(${hitSource})(this,x,y);}`;
const nodePoint=`function(u,v){if(!this.isConnected||this.ownerDocument!==document)return{ok:false};let node=this;while(node){const s=getComputedStyle(node),m=new DOMMatrixReadOnly(s.transform==='none'?undefined:s.transform);if(!m.is2D||m.a<=0||m.d<=0||Math.abs(m.b)>.00001||Math.abs(m.c)>.00001||s.perspective!=='none'||s.rotate&&s.rotate!=='none'&&s.rotate!=='0deg'||s.scale&&s.scale!=='none'&&s.scale.split(' ').some(value=>Number(value)<=0))return{ok:false};node=node.parentElement||node.getRootNode().host;}const r=this.getBoundingClientRect(),s=getComputedStyle(this),x=r.left+u*r.width,y=r.top+v*r.height;return{ok:r.width>0&&r.height>0&&s.visibility!=='hidden'&&s.display!=='none'&&Number(s.opacity)>0&&!this.disabled&&x>=0&&y>=0&&x<innerWidth&&y<innerHeight&&(${hitSource})(this,x,y),x,y,tag:this.tagName};}`;
module.exports={FrameRouter,nodeBox,nodePoint};
