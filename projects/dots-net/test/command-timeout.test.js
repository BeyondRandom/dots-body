'use strict';
const test=require('node:test'),assert=require('node:assert/strict'),{Controller}=require('../src/controller');
test('CDP timeout identifies the exact command and removes dialog waiter',async()=>{
 const realSet=global.setTimeout,realClear=global.clearTimeout;let timeout;
 global.setTimeout=fn=>{timeout=fn;return 1;};global.clearTimeout=()=>{};
 const tab={dialogWaiters:new Set()};
 try{const pending=Controller.prototype.waitCommand.call({},tab,new Promise(()=>{}),'Runtime.callFunctionOn');timeout();await assert.rejects(pending,e=>e.code==='COMMAND_TIMEOUT'&&e.command_method==='Runtime.callFunctionOn');assert.equal(tab.dialogWaiters.size,0);}finally{global.setTimeout=realSet;global.clearTimeout=realClear;}
});
