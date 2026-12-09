'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const { evalPath, toYaml } = require('./emit-lib.cjs');

const repo = path.resolve(__dirname, '..', '..');
const traceOf = f => fs.readFileSync(path.join(repo, 'golden', '_recorded', 'traces', `${f}.jsonl`), 'utf8').trim().split('\n').map(JSON.parse);
const index = () => JSON.parse(fs.readFileSync(path.join(repo, 'golden', '_recorded', 'index.json'), 'utf8'));

const doc = { a: { b: [{ code: '03-100', n: 1 }, { code: '03-200', n: 2 }] }, list: [1, 2, 3], waiting: null, map: { z: 1, a: 2 } };

test('path language', () => {
  assert.equal(evalPath(doc, 'a.b[1].n'), 2);
  assert.equal(evalPath(doc, 'a.b[-1].code'), '03-200');
  assert.deepEqual(evalPath(doc, 'a.b[*].code'), ['03-100', '03-200']);
  assert.equal(evalPath(doc, 'a.b[code=03-200].n'), 2);
  assert.equal(evalPath(doc, 'list.length'), 3);
  assert.equal(evalPath(doc, 'waiting'), null);
  assert.equal(evalPath(doc, 'nothing.here'), undefined);
  assert.deepEqual(evalPath(doc, 'map.$keys'), ['a', 'z']);
  assert.deepEqual(evalPath(doc.list, '[*]'), [1, 2, 3]);
});

test('yaml keeps text as text', () => {
  const y = toYaml({ amount: '36500.00', n: 3, ok: true, none: null, word: 'yes', ar: 'عدد', ref: '$x', list: ['a', 'b'] });
  assert.match(y, /amount: "36500.00"/);
  assert.match(y, /word: "yes"/);
  assert.match(y, /ref: "\$x"/);
  assert.match(y, /list: \[a, b\]/);
});

// ---- selectors (emit-cases.cjs parseSel / select)
test('selectors: a trace line must be the call the selector names; #n picks the n-th, #-1 the last, #* all', () => {
  const { parseSel, select } = require('./emit-cases.cjs');
  assert.deepEqual(parseSel('L88 GET /api/x'), { line: 88, method: 'GET', prefix: '/api/x', n: 0 });
  assert.deepEqual(parseSel('POST /api/y#-1'), { line: null, method: 'POST', prefix: '/api/y', n: -1 });
  assert.equal(parseSel('POST /api/y#*').n, '*');
  assert.throws(() => parseSel('nonsense'));
  const calls = [{ line: 3, method: 'POST', path: '/api/a/1' }, { line: 5, method: 'GET', path: '/api/b' }, { line: 7, method: 'POST', path: '/api/a/2' }];
  assert.equal(select(calls, 'L5 GET /api/b')[0].line, 5);
  assert.throws(() => select(calls, 'L5 POST /api/b'), /trace line 5 is GET/, 'a re-recorded trace cannot shift a case silently');
  assert.equal(select(calls, 'POST /api/a#1')[0].line, 7);
  assert.equal(select(calls, 'POST /api/a#-1')[0].line, 7);
  assert.equal(select(calls, 'POST /api/a#*').length, 2);
  assert.throws(() => select(calls, 'DELETE /api/a'), /matches nothing/);
});

// ---- learn: an id the legacy test read from a response becomes a saved variable of the step that made it
test('learn names the step that produced a read id', () => {
  const { build } = require('./emit-cases.cjs');
  const { SPECS } = require('./emit-specs.cjs');
  const k = build('BR-GL03', SPECS['BR-GL03'], traceOf('gl9'), index());
  const reverse = k.steps.find(s => s.do === 'ledger.journal_entry.reverse' && s.save_as === 'reversal_entry');
  assert.ok(reverse, 'the reversal step saves reversal_entry');
  assert.ok(k.steps.some(s => JSON.stringify(s.with || {}).includes('"$reversal_entry"')), 'and a later step uses it');
});

// ---- differences: BR-WF04 / BR-WF03 on a recorded accounting case (owner decision 2026-11-26)
test('the creator approving his own journal becomes a declared substitute, the legacy result goes to legacy_actual', () => {
  const { build, differenceOf } = require('./emit-cases.cjs');
  const { SPECS } = require('./emit-specs.cjs');
  const calls = traceOf('accounts5');
  const k = build('BR-AC01', SPECS['BR-AC01'], calls, index());
  k.duties.adjust(k.users);
  const d = differenceOf(k, SPECS['BR-AC01'], calls);
  const own = d.legacy_actual.self_decisions;
  assert.ok(own.length > 0);
  for (const x of own) assert.equal(calls[x.line - 1].actor, x.by, 'each self decision is the recorded actor');
  assert.deepEqual(d.expected_new.creator_decision, { status: 422, code: 'workflow.self_approval' });
  assert.deepEqual(d.expected_new.declared_routes, ['journal_entry']);
  assert.equal(k.users['admin-2'].substitute_for, 'admin');
  const approvals = k.steps.filter(s => s.do === 'ledger.journal_entry.approve');
  assert.ok(approvals.every(s => s.as === 'admin-2' ? s.substitute.for === 'admin' : s.expect_error.code === 'workflow.self_approval'));
  assert.ok(!approvals.some(s => s.as === 'admin' && !s.expect_error), 'the creator never approves in the body');
});

// ---- --check: the tool reports, and fails on, a case file that is not what it would write
test('--check passes on the committed cases and fails on a tampered copy', () => {
  const run = (...extra) => spawnSync(process.execPath, [path.join(__dirname, 'emit-cases.cjs'), '--check', ...extra], { encoding: 'utf8' });
  const clean = run();
  assert.equal(clean.status, 0, clean.stdout + clean.stderr);
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'estr-golden-'));
  try {
    fs.cpSync(path.join(repo, 'golden'), tmp, { recursive: true });
    const file = path.join(tmp, 'accounting', 'BR-AC05-vat-summary-output-minus-input.case.yaml');
    fs.writeFileSync(file, fs.readFileSync(file, 'utf8').replace(/net: "[^"]*"/, 'net: "1.00"'));
    fs.writeFileSync(path.join(tmp, 'accounting', 'BR-AC05-old-slug.case.yaml'), 'id: BR-AC05\n');
    const bad = run('--out', tmp);
    assert.equal(bad.status, 1);
    assert.match(bad.stderr, /differs: .*BR-AC05-vat-summary/);
    assert.match(bad.stderr, /stray case file: .*BR-AC05-old-slug/);
  } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
});
