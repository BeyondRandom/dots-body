'use strict';
const fs=require('node:fs'),path=require('node:path'),{randomUUID,createHash}=require('node:crypto');
const MAX_FILE=50*1024*1024,MAX_UPLOADS=250*1024*1024,LIMIT=100;
function fail(code){const error=Error(code);error.code=code;throw error;}
function safeName(value){return path.basename(String(value)).replace(/[<>:"/\\|?*\x00-\x1f]/g,'_').slice(-120)||'file';}
async function digest(filename){const hash=createHash('sha256');for await(const chunk of fs.createReadStream(filename))hash.update(chunk);return hash.digest('hex');}
class Transfers{
 constructor(root,downloadRoot){
  this.root=path.resolve(root);this.uploadRoot=path.join(this.root,'uploads');this.downloadRoot=downloadRoot&&path.resolve(downloadRoot);this.manifest=path.join(this.root,'files.json');this.uploads=new Map();this.downloads=new Map();this.live=new Map();this.staging=false;
  fs.mkdirSync(this.uploadRoot,{recursive:true});this.assertDirectory(this.root);this.assertDirectory(this.uploadRoot);
  if(fs.existsSync(this.manifest)){
   if(fs.statSync(this.manifest).size>512*1024)fail('TRANSFER_METADATA_LIMIT');const data=JSON.parse(fs.readFileSync(this.manifest,'utf8'));if(data.version!==1||!Array.isArray(data.uploads)||!Array.isArray(data.downloads)||data.uploads.length>LIMIT||data.downloads.length>LIMIT)fail('TRANSFER_METADATA_INVALID');
   for(const row of data.uploads){if(!/^[a-f0-9-]{36}$/.test(row.file_id)||typeof row.name!=='string'||!Number.isSafeInteger(row.bytes)||row.bytes<0||row.bytes>MAX_FILE||!/^[a-f0-9]{64}$/.test(row.sha256))fail('TRANSFER_METADATA_INVALID');this.uploads.set(row.file_id,row);}
   for(const row of data.downloads){if(!/^[a-f0-9-]{36}$/.test(row.download_id)||typeof row.name!=='string')fail('TRANSFER_METADATA_INVALID');if(['progressing','paused','interrupted'].includes(row.state))row.state='interrupted_unknown';this.downloads.set(row.download_id,row);}
   this.persist();
  }
 }
 assertDirectory(directory){if(fs.lstatSync(directory).isSymbolicLink())fail('TRANSFER_DIRECTORY_LINK');}
 uploadPath(id,name){if(!/^[a-f0-9-]{36}$/.test(id))fail('FILE_EXPIRED');name=name||this.uploads.get(id)?.name;if(!name||safeName(name)!==name)fail('FILE_EXPIRED');return path.join(this.uploadRoot,id,name);}
 persist(){const bytes=JSON.stringify({version:1,uploads:[...this.uploads.values()],downloads:[...this.downloads.values()]});if(Buffer.byteLength(bytes)>512*1024)fail('TRANSFER_METADATA_LIMIT');const temp=this.manifest+'.'+randomUUID()+'.tmp';let fd;try{fd=fs.openSync(temp,'wx',0o600);fs.writeFileSync(fd,bytes);fs.fsyncSync(fd);fs.closeSync(fd);fd=undefined;fs.renameSync(temp,this.manifest);}finally{if(fd!==undefined)fs.closeSync(fd);if(fs.existsSync(temp))fs.unlinkSync(temp);}}
 agentWorkspace(){const folder=path.join(this.root,'agent-files');fs.mkdirSync(folder,{recursive:true});this.assertDirectory(this.root);this.assertDirectory(folder);if(fs.realpathSync(folder).toLowerCase()!==path.resolve(folder).toLowerCase())fail('AGENT_WORKSPACE_LINK');return folder;}
 async stageAgent(name){
  if(typeof name!=='string'||!name||name.length>120||path.basename(name)!==name||safeName(name)!==name||name==='.'||name==='..'||/[. ]$/.test(name))fail('AGENT_FILE_NAME_INVALID');
  const source=path.join(this.agentWorkspace(),name),before=await fs.promises.lstat(source);
  if(!before.isFile()||before.isSymbolicLink()||before.nlink!==1)fail('AGENT_FILE_LINK');
  const file=await fs.promises.open(source,fs.constants.O_RDONLY|(fs.constants.O_NOFOLLOW||0));
  try{const opened=await file.stat();if(!opened.isFile()||opened.nlink!==1||opened.dev!==before.dev||opened.ino!==before.ino)fail('AGENT_FILE_CHANGED');return await this.stage(source,'agent_workspace',file,opened);}finally{await file.close();}
 }
 removeAgent(id){if(this.uploads.get(id)?.origin!=='agent_workspace')fail('OWNER_FILE_CONTROL_ONLY');return this.remove(id);}
 async stage(source,origin='owner',opened=null,openedStat=null){
  if(this.staging)fail('FILE_STAGE_BUSY');this.staging=true;let destination;
  try{const stat=openedStat||await fs.promises.stat(source);if(!stat.isFile()||stat.size>MAX_FILE)fail('FILE_SIZE_LIMIT');if(this.uploads.size>=LIMIT||[...this.uploads.values()].reduce((n,r)=>n+r.bytes,0)+stat.size>MAX_UPLOADS)fail('UPLOAD_QUOTA_FULL');this.assertDirectory(this.uploadRoot);const file_id=randomUUID(),name=safeName(source);fs.mkdirSync(path.join(this.uploadRoot,file_id));destination=this.uploadPath(file_id,name);if(opened){await require('node:stream/promises').pipeline(opened.createReadStream({autoClose:false,start:0,end:stat.size}),fs.createWriteStream(destination,{flags:'wx',mode:0o600}));}else await fs.promises.copyFile(source,destination,fs.constants.COPYFILE_EXCL);const copied=await fs.promises.stat(destination);if(copied.size!==stat.size||copied.size>MAX_FILE)fail('SOURCE_CHANGED_DURING_STAGE');const row={file_id,name,bytes:copied.size,sha256:await digest(destination),origin,stagedUtc:new Date().toISOString()};this.uploads.set(file_id,row);try{this.persist();}catch(error){this.uploads.delete(file_id);throw error;}destination=null;return{ok:true,file:row};}
  finally{this.staging=false;if(destination){await fs.promises.unlink(destination).catch(()=>{});await fs.promises.rmdir(path.dirname(destination)).catch(()=>{});}}
 }
 async resolve(ids){
  if(!Array.isArray(ids)||ids.length<1||ids.length>10||new Set(ids).size!==ids.length)fail('FILE_IDS_INVALID');this.assertDirectory(this.uploadRoot);const files=[];
  for(const id of ids){const row=this.uploads.get(id);if(!row)fail('FILE_EXPIRED');const filename=this.uploadPath(id);this.assertDirectory(path.dirname(filename));const stat=await fs.promises.lstat(filename).catch(()=>null);if(!stat||!stat.isFile()||stat.isSymbolicLink()||stat.size!==row.bytes||await digest(filename)!==row.sha256)fail('STAGED_FILE_CHANGED');files.push({path:filename,...row});}
  return files;
 }
 remove(id){if(!this.uploads.has(id))fail('FILE_EXPIRED');this.assertDirectory(this.uploadRoot);const filename=this.uploadPath(id);this.assertDirectory(path.dirname(filename));fs.rmSync(filename,{force:true});fs.rmdirSync(path.dirname(filename));this.uploads.delete(id);this.persist();return{ok:true,file_id:id,removed:true};}
 list({kind='uploads',offset=0,count=30,file_id,download_id}={}){
  if(!['uploads','downloads'].includes(kind))fail('TRANSFER_KIND_INVALID');const source=kind==='uploads'?this.uploads:this.downloads,exact=kind==='uploads'?file_id:download_id;
  const rows=exact?(source.has(exact)?[source.get(exact)]:[]):[...source.values()].reverse();
  return{ok:true,kind,agent_workspace:{path:this.agentWorkspace(),stage_action:'stage_agent_file',name_argument:'file_name',meaning:'Create task-authorized files here through the connected local shell, then stage by leaf filename. No owner file-picker step is needed for these files. Other source paths remain owner-selected.'},files:rows.slice(offset,offset+count).map(row=>kind==='uploads'?{...row,scope:row.origin==='agent_workspace'?'Agent-workspace copy; only this file_id can be uploaded':'Owner-staged copy; only this file_id can be uploaded'}:{...row,can_resume:!!this.live.get(row.download_id)?.canResume(),requests:{pause:{action:'download_pause',download_id:row.download_id},resume:{action:'download_resume',download_id:row.download_id},cancel:{action:'download_cancel',download_id:row.download_id}}}),total:rows.length,next:offset+count<rows.length?{tool:'browser_session',arguments:{action:'files',kind,offset:offset+count,count}}:null,limits:{max_file_bytes:MAX_FILE,max_upload_bytes:MAX_UPLOADS,max_uploads:LIMIT,download_metadata:LIMIT},next_step:kind==='uploads'?'Use browser_action upload with exact file_ids and a fresh file-upload target. Generated files can be staged from agent_workspace.path using stage_agent_file; owners can also select/revoke other files in Dots Body.':'Only recorded owned downloads can be controlled. Interrupted records after browser restart cannot resume; inspect before explicitly requesting a new download. Saved files never execute automatically.'};
 }
 download(item,tab_id,session_id){
  if(!this.downloadRoot){item.cancel();return;}fs.mkdirSync(this.downloadRoot,{recursive:true});this.assertDirectory(this.downloadRoot);
  while(this.downloads.size>=LIMIT){const old=[...this.downloads].find(([id])=>!this.live.has(id));if(!old){item.cancel();return;}this.downloads.delete(old[0]);}
  const download_id=randomUUID(),name=safeName(item.getFilename()),save_path=path.join(this.downloadRoot,download_id+'-'+name),row={download_id,tab_id,session_id,name,mime_type:item.getMimeType(),save_path,received_bytes:0,total_bytes:item.getTotalBytes(),state:'progressing',startedUtc:new Date().toISOString()};
  if(row.total_bytes>MAX_FILE){item.cancel();row.state='cancelled';row.error='DOWNLOAD_SIZE_LIMIT';this.downloads.set(download_id,row);this.persist();return;}
  item.setSavePath(save_path);this.downloads.set(download_id,row);this.live.set(download_id,item);try{this.persist();}catch(error){item.cancel();this.live.delete(download_id);throw error;}
  let lastWrite=Date.now();const update=(state,final=false)=>{
   row.state=item.isPaused()?'paused':state;row.received_bytes=item.getReceivedBytes();row.total_bytes=item.getTotalBytes();row.updatedUtc=new Date().toISOString();
   if(row.received_bytes>MAX_FILE||row.total_bytes>MAX_FILE){row.error='DOWNLOAD_SIZE_LIMIT';item.cancel();}
   if(final){row.state=state;row.completedUtc=row.updatedUtc;this.live.delete(download_id);}
   if(final||Date.now()-lastWrite>500){lastWrite=Date.now();try{this.persist();}catch{item.cancel();}}
  };
  item.on('updated',(_event,state)=>update(state));item.once('done',(_event,state)=>update(state,true));
 }
 control(action,id){const item=this.live.get(id),row=this.downloads.get(id);if(!item||!row)fail('DOWNLOAD_NOT_ACTIVE');if(action==='download_pause')item.pause();else if(action==='download_resume'){if(!item.canResume())fail('DOWNLOAD_NOT_RESUMABLE');item.resume();}else if(action==='download_cancel')item.cancel();else fail('DOWNLOAD_ACTION_INVALID');if(this.live.has(id)){row.state=item.isPaused()?'paused':item.getState();this.persist();}return{ok:true,download:{...row},may_restart:action==='download_resume'};}
}
module.exports={Transfers,MAX_FILE,MAX_UPLOADS};
