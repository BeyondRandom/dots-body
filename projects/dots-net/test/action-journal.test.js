const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs'), os = require('node:os'), path = require('node:path');
const {ActionJournal, signature} = require('../src/action-journal');

test('Journal survives restart without storing typed text and marks interrupted outcomes unknown', () => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'dots-journal-'));
  const file = path.join(directory, 'actions.json');
  try {
    const first = new ActionJournal(file);
    const args = {action: 'fill', text: 'private fixture value', action_id: 'a'};
    first.begin('a', args, 'previous-session');
    assert.ok(!fs.readFileSync(file, 'utf8').includes(args.text));
    const second = new ActionJournal(file);
    assert.equal(second.get('a').result.state, 'interrupted_unknown');
    assert.equal(JSON.parse(fs.readFileSync(file, 'utf8')).records[0].result.state, 'interrupted_unknown');
    assert.equal(second.begin('a', {text: args.text, action_id: 'a', action: 'fill'}, 'new-session').prior.state, 'interrupted_unknown');
    assert.throws(() => second.begin('a', {...args, text: 'different'}, 'new-session'), /ACTION_ID_REUSED/);
    const {record} = second.begin('b', {action: 'click'}, 'next-session');
    second.finish(record, {ok: true, action_id: 'b', state: 'submitted'});
    assert.equal(new ActionJournal(file).get('b').result.state, 'submitted');
    assert.equal(new ActionJournal(file).get('b').result.session_id, 'next-session');
  } finally { const resolved=path.resolve(directory); assert.ok(resolved.startsWith(path.resolve(os.tmpdir())+path.sep+'dots-journal-')); fs.rmSync(resolved, {recursive: true, force: true}); }
});

test('Journal is bounded and write failure prevents admission of new input', () => {
  const journal = new ActionJournal(null, 2);
  for (const id of ['a', 'b', 'c']) {
    const {record} = journal.begin(id, {action: 'click'}, 'session');
    journal.finish(record, {ok: true, state: 'submitted'});
  }
  assert.equal(journal.records.size, 2);
  assert.equal(journal.get('a'), undefined);
  journal.flush = () => { throw Error('disk unavailable'); };
  assert.throws(() => journal.begin('d', {}, 'session'), /disk unavailable/);
  assert.equal(journal.get('d'), undefined);
  assert.equal(signature({a: 1, b: 2}), signature({b: 2, a: 1}));
});
