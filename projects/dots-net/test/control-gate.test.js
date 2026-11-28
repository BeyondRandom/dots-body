'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const {ControlGate}=require('../src/control-gate');

test('Pause is immediate and Resume never revives an old admission',()=>{
  const gate=new ControlGate(),old=gate.ticket();gate.check(old);
  gate.set(true);assert.throws(()=>gate.check(old),{code:'MANUAL_TAKEOVER'});
  gate.set(false);assert.throws(()=>gate.check(old),{code:'CONTROL_CHANGED'});
  gate.check(gate.ticket());
});
