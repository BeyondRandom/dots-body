'use strict';
const {app,BrowserWindow,ipcMain}=require('electron');
const path=require('node:path'),fs=require('node:fs'),os=require('node:os'),net=require('node:net'),crypto=require('node:crypto');
const {Controller}=require('./controller');
const root=path.join(os.homedir(),'.dots-net');fs.mkdirSync(root,{recursive:true});
const tokenPath=path.join(root,'connector-token');if(!fs.existsSync(tokenPath))fs.writeFileSync(tokenPath,crypto.randomBytes(32).toString('hex'),{mode:0o600,flag:'wx'});
const token=fs.readFileSync(tokenPath,'utf8').trim(),pipe='\\\\.\\pipe\\DotsNet-v1-'+os.userInfo().username;
app.setName('Dots Net');app.setPath('userData',path.join(root,'profile'));app.setAppUserModelId('DotsHelpers.DotsNet');
if(process.argv.includes('--quit-for-update')){require('./lifecycle').exitForUpdate(app);}else if(!app.requestSingleInstanceLock()){app.quit();}else{
 let win,controller,server,quitting=false;
 function requestExit(){if(quitting)return;quitting=true;controller?.setManual(true);server?.close();Promise.resolve(controller?.checkpointProfile()).catch(()=>{}).finally(()=>app.quit());}
 app.on('second-instance',(_event,args,_directory,data)=>{if(data?.quitForUpdate||args.includes('--quit-for-update')){requestExit();return;}if(win){win.show();win.focus();}});
 app.on('before-quit',()=>{quitting=true;server?.close();});
 app.whenReady().then(async()=>{
  const iconPath=path.join(__dirname,'../assets/dots-net.ico');
  win=new BrowserWindow({title:'Dots Net',width:1280,height:900,minWidth:760,minHeight:540,backgroundColor:'#0c1220',autoHideMenuBar:true,icon:iconPath,webPreferences:{preload:path.join(__dirname,'preload.js'),sandbox:true,contextIsolation:true,nodeIntegration:false,webSecurity:true,devTools:false}});
  win.webContents.setWindowOpenHandler(()=>({action:'deny'}));win.webContents.on('will-navigate',e=>e.preventDefault());
  controller=new Controller(require('electron'),win,{journalPath:path.join(root,'actions.json'),downloadPath:path.join(app.getPath('downloads'),'Dots Net'),onChange:state=>{if(!win.isDestroyed())win.webContents.send('state',state);}});
  require('./shell-bridge').installShellBridge(ipcMain,win,controller);
  await win.loadFile(path.join(__dirname,'shell.html'));await controller.open('about:blank');
  win.on('close',event=>{if(!quitting){event.preventDefault();win.hide();}});
  server=net.createServer(socket=>{let input='';socket.setTimeout(20000,()=>socket.destroy());socket.on('error',()=>{});socket.on('data',async bytes=>{input+=bytes.toString('utf8');if(input.length>1024*1024){socket.destroy();return;}const at=input.indexOf('\n');if(at<0)return;socket.pause();
   try{const req=JSON.parse(input.slice(0,at));const supplied=Buffer.from(String(req.token||'')),expected=Buffer.from(token);if(supplied.length!==expected.length||!crypto.timingSafeEqual(supplied,expected))throw Error('Connector authentication failed');require('./tools').validate(req.name,req.arguments);const result=await controller.dispatch(req.name,req.arguments,req.local_ui===true?{source:'local'}:{activity_context:req.activity_context});socket.end(JSON.stringify(result)+'\n');}catch(error){socket.end(JSON.stringify({ok:false,error:error.code||error.message,command_method:error.command_method||null,capture_stage:error.capture_stage||null})+'\n');}
  });});server.on('error',error=>{win.webContents.send('connection-error',error.message);});server.listen(pipe);
  if(process.argv.includes('--tray'))win.hide();
 });
 app.on('window-all-closed',()=>{if(quitting)app.quit();});
}
