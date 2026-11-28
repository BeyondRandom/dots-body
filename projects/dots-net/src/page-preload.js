'use strict';
// Electron replaces prompt() with an unsupported-operation error. Restore only
// this narrow DOM function; remote pages receive no general IPC or Node access.
const {contextBridge,ipcRenderer}=require('electron');
contextBridge.exposeInMainWorld('__dotsPrompt', (message,initial)=>ipcRenderer.sendSync('dots-page-prompt-v1',{
  message:String(message??'').slice(0,1200),initial:String(initial??'').slice(0,1000)
}));
contextBridge.executeInMainWorld({func:()=>{window.prompt=(message='',initial='')=>window.__dotsPrompt(message,initial);}});
