'use strict';
// Runs legacy ESTR 5.0 tests with the recorder and writes one trace per test file, plus an index that links each BR id to the
// legacy tests that exercise it and to the calls they made.
//
//   node tools/golden-extractor/extract.cjs --legacy ../legacy --out golden/_recorded [--files flow3,gl9,...]
//
// The legacy tree is never modified: it is copied to a temporary folder and the tests run there (they write data files).
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const { redactString } = require('./redact.cjs');

const args = Object.fromEntries(process.argv.slice(2).reduce((acc, v, i, a) => (i % 2 === 0 ? acc.push([v.replace(/^--/, ''), a[i + 1]]) : acc, acc), []));
const repo = path.resolve(__dirname, '..', '..');
const legacy = path.resolve(args.legacy || path.join(repo, '..', 'legacy'));
const out = path.resolve(args.out || path.join(repo, 'golden', '_recorded'));
const only = args.files ? new Set(args.files.split(',').map(s => s.trim())) : null;

const work = fs.mkdtempSync(path.join(os.tmpdir(), 'estr-legacy-'));
fs.cpSync(legacy, work, { recursive: true });
for (const f of walk(work)) fs.chmodSync(f, 0o644);
fs.rmSync(out, { recursive: true, force: true });
fs.mkdirSync(path.join(out, 'traces'), { recursive: true });

const files = fs.readdirSync(path.join(work, 'test')).filter(f => f.endsWith('.test.cjs')).filter(f => !only || only.has(f.replace('.test.cjs', ''))).sort();
const results = [];
for (const f of files) {
  const started = Date.now();
  const run = spawnSync(process.execPath, ['--test', '--test-reporter=tap', path.join('test', f)], {
    cwd: work, encoding: 'utf8', timeout: 15 * 60 * 1000, maxBuffer: 64 * 1024 * 1024,
    env: { ...process.env, NODE_OPTIONS: `--require ${path.join(__dirname, 'record.cjs')}`, ESTR_TRACE_DIR: path.join(out, 'traces'), NODE_NO_WARNINGS: '1' },
  });
  const tap = run.stdout || '';
  const pass = Number((tap.match(/^# pass (\d+)/m) || [])[1] || 0);
  const fail = Number((tap.match(/^# fail (\d+)/m) || [])[1] || 0);
  const skippedFile = path.join(out, 'traces', f.replace('.test.cjs', '.skipped'));
  const nonLoopbackSkipped = fs.existsSync(skippedFile) ? Number(fs.readFileSync(skippedFile, 'utf8')) : 0;
  fs.rmSync(skippedFile, { force: true });
  results.push({ file: f, exit: run.status, pass, fail, seconds: Math.round((Date.now() - started) / 1000), nonLoopbackSkipped });
  fs.writeFileSync(path.join(out, 'traces', f.replace('.test.cjs', '.tap')), redactString(tap + (run.stderr ? '\n# stderr\n' + run.stderr : '')));
  console.log(`${f}: exit ${run.status} pass ${pass} fail ${fail}`);
}

// BR index from the rules table: "| BR-xx | rule | route | tests |"
const rules = fs.readFileSync(path.join(legacy, 'docs', 'business-rules.md'), 'utf8').split('\n')
  .filter(l => /^\| BR-[A-Z]+\d+/.test(l))
  .map(l => { const c = l.split('|').map(s => s.trim()); return { id: c[1], rule: c[2], route: c[3], tests: c[4] || '' }; });
const traces = {};
for (const t of fs.readdirSync(path.join(out, 'traces')).filter(f => f.endsWith('.jsonl'))) {
  traces[t.replace('.jsonl', '')] = fs.readFileSync(path.join(out, 'traces', t), 'utf8').trim().split('\n').map(JSON.parse);
}
const index = rules.map(r => {
  const files = [...r.tests.matchAll(/`([a-z0-9]+)`/g)].map(m => m[1]);
  const calls = [];
  for (const file of files) {
    for (const c of traces[file] || []) {
      if (c.test && (c.test.includes(r.id) || c.test.includes(r.id.replace(/^BR-/, '')))) calls.push({ file, seq: c.seq, test: c.test });
    }
  }
  const tests = [...new Set(calls.map(c => `${c.file}: ${c.test}`))];
  return { id: r.id, legacyTests: files, recorded: files.some(f => traces[f]), testsNamingTheRule: tests, calls: calls.length };
});
fs.writeFileSync(path.join(out, 'index.json'), JSON.stringify({ legacyVersion: require(path.join(legacy, 'package.json')).version, node: process.version, files: results, rules: index }, null, 1) + '\n');
console.log(JSON.stringify({ files: results.length, pass: results.reduce((a, r) => a + r.pass, 0), fail: results.reduce((a, r) => a + r.fail, 0), rules: index.length, rulesWithRecordedTests: index.filter(r => r.recorded).length, rulesNamedInATest: index.filter(r => r.testsNamingTheRule.length).length }));
fs.rmSync(work, { recursive: true, force: true });

function* walk(dir) { for (const e of fs.readdirSync(dir, { withFileTypes: true })) { const p = path.join(dir, e.name); if (e.isDirectory()) yield* walk(p); else yield p; } }
