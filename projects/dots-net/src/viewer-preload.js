const {contextBridge,ipcRenderer}=require('electron');
contextBridge.exposeInMainWorld('viewer',{onFrame:callback=>ipcRenderer.on('viewer-frame',(_event,frame)=>callback(frame))});
