const {contextBridge,ipcRenderer}=require('electron');
contextBridge.exposeInMainWorld('dots',{watch:(tab_id,follow)=>ipcRenderer.invoke('watch-tab',{tab_id,follow}),call:(name,args)=>ipcRenderer.invoke('browser',name,args),onState:callback=>ipcRenderer.on('state',(_e,state)=>callback(state))});
