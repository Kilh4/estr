#!/usr/bin/env node
// Golden extractor (phase 0 task 3, estr-legacy-extraction skill).
// Runs the legacy ESTR 5.0 tests that prove the chosen business rules and records what the legacy system
// actually returned. Expected values in golden cases come from these recordings, never from reading the rule.
//
//   node tools/golden-extractor/extract.cjs <legacyDir> <outDir> <BR-prefix> [<BR-prefix> ...]
//   e.g. node tools/golden-extractor/extract.cjs ../legacy golden/_recorded BR-GL BR-FL BR-M BR-F06 BR-F07
//
// legacy/ is never written: the tests run in a temporary copy.
'use strict';
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const [legacyArg, outArg, ...prefixes] = process.argv.slice(2);
if (!legacyArg || !outArg || prefixes.length === 0) {
  console.error('usage: extract.cjs <legacyDir> <outDir> <BR-prefix>...');
  process.exit(2);
}
const legacyDir = path.resolve(legacyArg);
const outDir = path.resolve(outArg);
const hook = path.join(__dirname, 'record-hook.cjs');

// 1. Which tests prove the rules: docs/business-rules.md, last column names the test file.
const rules = fs.readFileSync(path.join(legacyDir, 'docs', 'business-rules.md'), 'utf8').split('\n')
  .filter((l) => /^\|\s*BR-/.test(l))
  .map((l) => { const c = l.split('|').map((x) => x.trim()); return { id: c[1], text: c[2], route: c[3], test: c[c.length - 2] }; });
const chosen = rules.filter((r) => prefixes.some((p) => r.id === p || (r.id.startsWith(p) && /^\d/.test(r.id.slice(p.length)))));
const testOf = (r) => (r.test.match(/`([a-z0-9]+)`/) || [])[1];
const files = [...new Set(chosen.map(testOf).filter(Boolean))].map((n) => `${n}.test.cjs`)
  .filter((f) => fs.existsSync(path.join(legacyDir, 'test', f)));

// 2. Run them in a throwaway copy with the recording hook.
const work = fs.mkdtempSync(path.join(os.tmpdir(), 'estr-legacy-'));
fs.cpSync(legacyDir, work, { recursive: true });
for (const f of walk(work)) fs.chmodSync(f, 0o644);
fs.mkdirSync(outDir, { recursive: true });
const summary = [];
for (const f of files) {
  const rec = path.join(outDir, f.replace('.test.cjs', '.jsonl'));
  fs.writeFileSync(rec, '');
  const r = spawnSync(process.execPath, ['--require', hook, '--test', '--test-reporter=tap', path.join('test', f)], {
    cwd: work, env: { ...process.env, GOLDEN_RECORD_FILE: rec }, encoding: 'utf8', timeout: 300000,
  });
  const pass = (r.stdout.match(/^# pass (\d+)/m) || [])[1];
  const fail = (r.stdout.match(/^# fail (\d+)/m) || [])[1];
  const calls = fs.readFileSync(rec, 'utf8').split('\n').filter(Boolean).length;
  summary.push({ file: f, exit: r.status, pass: Number(pass), fail: Number(fail), calls, rules: chosen.filter((x) => `${testOf(x)}.test.cjs` === f).map((x) => x.id) });
}
fs.rmSync(work, { recursive: true, force: true });

const index = {
  legacy_version: JSON.parse(fs.readFileSync(path.join(legacyDir, 'package.json'), 'utf8')).version,
  recorded_at: new Date().toISOString(),
  node: process.version,
  prefixes,
  rules_selected: chosen.map((r) => ({ id: r.id, test: testOf(r) || null, route: r.route })),
  rules_without_test_file: chosen.filter((r) => !testOf(r) || !files.includes(`${testOf(r)}.test.cjs`)).map((r) => r.id),
  runs: summary,
};
fs.writeFileSync(path.join(outDir, 'index.json'), JSON.stringify(index, null, 2) + '\n');
for (const s of summary) console.log(`${s.file}: exit=${s.exit} pass=${s.pass} fail=${s.fail} recorded_calls=${s.calls} rules=${s.rules.join(',')}`);
console.log(`rules selected: ${chosen.length}; without a runnable test file: ${index.rules_without_test_file.length}`);
process.exit(summary.every((s) => s.exit === 0) ? 0 : 1);

function walk(d) {
  return fs.readdirSync(d, { withFileTypes: true }).flatMap((e) => e.isDirectory() ? walk(path.join(d, e.name)) : [path.join(d, e.name)]);
}
