'use strict';
// Local installer entry point; no MCP command or arbitrary process launcher.
// Acquiring the owned profile's lock proves the old browser released it.
function exitForUpdate(app){
 let attempts=0;
 const request=()=>{
  if(app.requestSingleInstanceLock({quitForUpdate:true})){app.releaseSingleInstanceLock();app.quit();return;}
  if(++attempts>=100){app.exit(1);return;}
  setTimeout(request,100);
 };
 request();
}
module.exports={exitForUpdate};
