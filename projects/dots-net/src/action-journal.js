'use strict';
const fs = require('node:fs');
const path = require('node:path');
const {createHash, randomUUID} = require('node:crypto');

function signature(args) {
  // Request key order is immaterial. Values are hashed and never written to the journal.
  const ordered = Object.fromEntries(Object.keys(args).sort().map(key => [key, args[key]]));
  return createHash('sha256').update(JSON.stringify(ordered)).digest('hex');
}

class ActionJournal {
  constructor(filename, limit = 200) {
    this.filename = filename;
    this.limit = limit;
    this.records = new Map();
    if (!filename || !fs.existsSync(filename)) return;
    const bytes = fs.readFileSync(filename);
    if (bytes.length > 1024 * 1024) throw Error('Action journal exceeds its bounded size.');
    const data = JSON.parse(bytes.toString('utf8'));
    if (data.version !== 1 || !Array.isArray(data.records)) throw Error('Unsupported action journal.');
    let recovered = false;
    for (const record of data.records.slice(-limit)) {
      if (!record || typeof record.id !== 'string' || typeof record.signature !== 'string' || !record.result) throw Error('Invalid action journal record.');
      if (record.result.state === 'in_progress') {
        recovered = true;
        record.result = {...record.result, ok: false, state: 'interrupted_unknown',
          next_step: 'The previous browser process ended before recording a result. Observe the current page; never replay an uncertain submission.'};
      }
      this.records.set(record.id, record);
    }
    if (recovered) this.flush();
  }

  get(id) { return this.records.get(id); }

  begin(id, args, sessionId) {
    if (typeof id !== 'string' || !id || id.length > 80) throw Error('A bounded action_id is required.');
    const fingerprint = signature(args);
    const prior = this.get(id);
    if (prior) {
      if (prior.signature !== fingerprint) throw Error('ACTION_ID_REUSED');
      return {prior: prior.result};
    }
    const record = {id, signature: fingerprint, result: {ok: false, action_id: id,
      session_id: sessionId, source:'browser', action:args.action, tab_id:args.tab_id, state: 'in_progress', startedUtc: new Date().toISOString()}};
    this.records.set(id, record);
    try { this.flush(); }
    catch (error) { this.records.delete(id); throw error; }
    if(this.onBegin)try{this.onBegin(record,args);}catch{}
    return {record};
  }

  finish(record, result) {
    record.result = {...result, session_id: record.result.session_id};
    this.flush();if(this.onFinish)try{this.onFinish(record);}catch{}
    return record.result;
  }

  flush() {
    while (this.records.size > this.limit) {
      const first = [...this.records].find(([, value]) => value.result.state !== 'in_progress');
      if (!first) break;
      this.records.delete(first[0]);
    }
    if (!this.filename) return;
    fs.mkdirSync(path.dirname(this.filename), {recursive: true});
    const temporary = this.filename + '.' + randomUUID() + '.tmp';
    let descriptor;
    try {
      descriptor = fs.openSync(temporary, 'wx', 0o600);
      const serialized=JSON.stringify({version: 1, records: [...this.records.values()]});if(Buffer.byteLength(serialized)>1024*1024)throw Error('Action journal exceeds1 MiB.');
      fs.writeFileSync(descriptor, serialized);
      fs.fsyncSync(descriptor);
      fs.closeSync(descriptor); descriptor = undefined;
      fs.renameSync(temporary, this.filename);
    } finally {
      if (descriptor !== undefined) fs.closeSync(descriptor);
      if (fs.existsSync(temporary)) fs.unlinkSync(temporary);
    }
  }
}
module.exports = {ActionJournal, signature};
