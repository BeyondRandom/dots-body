'use strict';
// Electron44.5.1 otherwise opens an OS message box in parallel with CDP's
// Page.javascriptDialogOpening. A CDP decision unblocks Chromium but can leave
// that OS box alive. Own the narrow dialog callback so there is one UI/decision.
// Private event is intentionally isolated and runtime-pinned; requalify on upgrade.
// https://github.com/electron/electron/blob/v44.5.1/lib/browser/api/web-contents.ts#L768
function ownsFrame(wc,frame){try{return !!frame&&!wc.isDestroyed()&&!frame.isDestroyed()&&!frame.detached&&frame.top===wc.mainFrame;}catch{return false;}}
function installDialogBroker(wc,onOpen){
 if(process.versions.electron!=='44.5.1'||wc.listenerCount('-run-dialog')!==1)throw Error('Unqualified Electron dialog runtime. Expected44.5.1 with one native dialog handler.');
 wc.removeAllListeners('-run-dialog');
 wc.on('-run-dialog',(info,reply)=>{
  try{
   if(!['alert','confirm','prompt'].includes(info.dialogType)||!ownsFrame(wc,info.frame)){reply(false,'');return;}
   onOpen({type:info.dialogType,message:String(info.messageText||'').slice(0,1200),url:info.frame.url,owner:info.frame},reply);
  }catch{reply(false,'');}
 });
}
module.exports={installDialogBroker,ownsFrame};
