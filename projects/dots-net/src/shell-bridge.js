'use strict';
function installShellBridge(ipcMain,win,controller){
 const trusted=event=>{if(win.isDestroyed()||event.sender!==win.webContents||event.senderFrame!==win.webContents.mainFrame)throw Error('Untrusted browser shell');};
 ipcMain.handle('browser',async(event,name,args)=>{trusted(event);if(name!=='browser_session'||!['status','tabs','pause','resume'].includes(args?.action))throw Error('Read-only viewer: page controls belong to Dot.');require('./tools').validate(name,args);return controller.dispatch(name,args,{source:'local'});});
 ipcMain.handle('watch-tab',(event,args)=>{trusted(event);if(!args||typeof args.follow!=='boolean'||(!args.follow&&typeof args.tab_id!=='string'))throw Error('Invalid viewer selection');return controller.watch(args.tab_id,args.follow);});
 win.on('closed',()=>{ipcMain.removeHandler('browser');ipcMain.removeHandler('watch-tab');});
}
module.exports={installShellBridge};
