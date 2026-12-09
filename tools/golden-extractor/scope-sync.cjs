'use strict';
// Brings golden/scope/phase-2-3.json in line with golden/_recorded/index.json after a recording (P0-9 flips rules from to_record to
// recorded). It changes only `evidence`, `legacy_tests`, `test_names`, `record_in` and `duplicate_id`; ids, families and phases are decisions of
// the plan.
//   node tools/golden-extractor/scope-sync.cjs [--check]
const fs = require('node:fs');
const path = require('node:path');
const repo = path.resolve(__dirname, '..', '..');
const scopeFile = path.join(repo, 'golden', 'scope', 'phase-2-3.json');
const scope = JSON.parse(fs.readFileSync(scopeFile, 'utf8'));
const index = JSON.parse(fs.readFileSync(path.join(repo, 'golden', '_recorded', 'index.json'), 'utf8'));
// Rules whose legacy test was recorded but whose behaviour no recorded HTTP step shows: they still await a recording that can see it.
const NOT_OBSERVABLE = {
  'BR-AU02': 'audit14 plants the faults with SQL INSERTs and calls app.audit.run() in process; record an HTTP-visible scenario (P0-9 follow-up)',
};
let changed = 0;
// Compared by content, not by key order: a rebuilt entry lists its keys in another order than the file.
const canon = o => JSON.stringify(Object.keys(o).sort().map(k => [k, o[k]]));
for (const r of scope.rules) {
  // legacy/docs/business-rules.md uses a few ids twice for two rules (index duplicateId): the row is the one whose tests the scope names.
  const rows = index.rules.filter(x => x.id === r.id);
  const hit = rows.length > 1 ? rows.find(x => x.legacyTests.some(t => (r.legacy_tests || []).includes(t))) : rows[0];
  if (!hit) throw new Error(`${r.id} is not in the recorded index${rows.length > 1 ? ' (duplicate id: no row has the tests of the scope entry)' : ''}`);
  const evidence = !hit.recorded || NOT_OBSERVABLE[r.id] ? 'to_record' : (hit.testsNamingTheRule.length ? 'recorded' : 'by-meaning');
  const next = { ...r, evidence, legacy_tests: hit.legacyTests };
  delete next.record_in; delete next.record_note; delete next.test_names; delete next.duplicate_id;
  if (evidence === 'to_record') { next.record_in = 'P0-9'; if (NOT_OBSERVABLE[r.id]) next.record_note = NOT_OBSERVABLE[r.id]; } else next.test_names = hit.testsNamingTheRule;
  if (rows.length > 1) next.duplicate_id = `legacy uses ${r.id} for ${rows.length} rules (${rows.map(x => x.legacyTests.join('+')).join(' / ')}); this scope entry is the ${hit.legacyTests.join('+')} one; open question for the accountant`;
  if (canon(next) !== canon(r)) { changed++; for (const k of Object.keys(r)) delete r[k]; Object.assign(r, next); }
}
if (process.argv.includes('--check')) { console.log(`scope-sync: ${changed} rules differ`); process.exit(changed ? 1 : 0); }
fs.writeFileSync(scopeFile, JSON.stringify(scope, null, 1) + '\n');
console.log(`scope-sync: ${changed} rules updated`);
