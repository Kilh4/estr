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
let changed = 0;
for (const r of scope.rules) {
  // legacy/docs/business-rules.md uses a few ids twice for two rules (index duplicateId): the row is the one whose tests the scope names.
  const rows = index.rules.filter(x => x.id === r.id);
  const hit = rows.length > 1 ? rows.find(x => x.legacyTests.some(t => (r.legacy_tests || []).includes(t))) : rows[0];
  if (!hit) throw new Error(`${r.id} is not in the recorded index${rows.length > 1 ? ' (duplicate id: no row has the tests of the scope entry)' : ''}`);
  const evidence = !hit.recorded ? 'to_record' : (hit.testsNamingTheRule.length ? 'recorded' : 'by-meaning');
  const next = { ...r, evidence, legacy_tests: hit.legacyTests };
  delete next.record_in; delete next.test_names; delete next.duplicate_id;
  if (evidence === 'to_record') next.record_in = 'P0-9'; else next.test_names = hit.testsNamingTheRule;
  if (rows.length > 1) next.duplicate_id = `legacy uses ${r.id} for ${rows.length} rules (${rows.map(x => x.legacyTests.join('+')).join(' / ')}); this scope entry is the ${hit.legacyTests.join('+')} one; open question for the accountant`;
  if (JSON.stringify(next) !== JSON.stringify(r)) { changed++; Object.assign(r, next); }
}
if (process.argv.includes('--check')) { console.log(`scope-sync: ${changed} rules differ`); process.exit(changed ? 1 : 0); }
fs.writeFileSync(scopeFile, JSON.stringify(scope, null, 1) + '\n');
console.log(`scope-sync: ${changed} rules updated`);
