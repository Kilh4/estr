'use strict';
// Runs legacy ESTR 5.0 tests with the recorder and writes one trace per test file, plus an index that links each BR id to the
// legacy tests that exercise it and to the calls they made.
//
//   node tools/golden-extractor/extract.cjs --legacy ../legacy --out golden/_recorded [--files flow3,gl9,...]
//   With --files only those test files are run and replaced; every other trace and its index line is kept.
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
// Only what this tool writes is replaced, and with --files only the traces of those test files: the other recordings and their
// lines in index.json stay as they were (a partial run must never wipe evidence other cases cite). The README beside it is hand-written.
fs.mkdirSync(path.join(out, 'traces'), { recursive: true });
const indexFile = path.join(out, 'index.json');
const previous = only && fs.existsSync(indexFile) ? JSON.parse(fs.readFileSync(indexFile, 'utf8')) : null;
for (const t of fs.readdirSync(path.join(out, 'traces'))) {
  if (!only || only.has(t.replace(/\.(jsonl|tap|skipped)$/, ''))) fs.rmSync(path.join(out, 'traces', t), { force: true });
}
const today = new Date().toISOString().slice(0, 10);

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
  results.push({ file: f, exit: run.status, pass, fail, seconds: Math.round((Date.now() - started) / 1000), nonLoopbackSkipped, recordedAt: today });
  fs.writeFileSync(path.join(out, 'traces', f.replace('.test.cjs', '.tap')), redactString(tap + (run.stderr ? '\n# stderr\n' + run.stderr : '')));
  console.log(`${f}: exit ${run.status} pass ${pass} fail ${fail}`);
}

// Files recorded earlier and not re-run keep their line (with the day they were recorded).
const allResults = [...(previous ? previous.files.filter(r => !results.some(x => x.file === r.file)).map(r => ({ ...r, recordedAt: r.recordedAt || previous.recordedAt })) : []), ...results]
  .sort((a, b) => a.file.localeCompare(b.file));
// A test file counts as recorded when it ran here with exit 0 and no failure (a file without HTTP calls, like books, has no .jsonl).
const recordedFiles = new Set(allResults.filter(r => r.exit === 0 && r.fail === 0).map(r => r.file.replace('.test.cjs', '')));

// BR index from the rules table: "| BR-xx | rule | route | tests |". legacy/docs/business-rules.md uses some ids twice for two different
// rules (BR-BK04, BR-BK05): each row stays its own entry, marked duplicateId, so nobody merges two meanings silently.
const rules = fs.readFileSync(path.join(legacy, 'docs', 'business-rules.md'), 'utf8').split('\n')
  .filter(l => /^\| BR-[A-Z]+\d+/.test(l))
  .map(l => { const c = l.split('|').map(s => s.trim()); return { id: c[1], rule: c[2], route: c[3], tests: c[4] || '' }; });
const traces = {};
for (const t of fs.readdirSync(path.join(out, 'traces')).filter(f => f.endsWith('.jsonl'))) {
  traces[t.replace('.jsonl', '')] = fs.readFileSync(path.join(out, 'traces', t), 'utf8').trim().split('\n').map(JSON.parse);
}
const idCount = rules.reduce((m, r) => m.set(r.id, (m.get(r.id) || 0) + 1), new Map());
const index = rules.map(r => {
  let files = [...r.tests.matchAll(/`([a-z0-9]+)`/g)].map(m => m[1]);
  // A rule whose row lists no test file but that a recorded test names in its title (BR-R01: ageing5 "BR-R01/R02 ...") takes the
  // files of those tests, so a gap in the legacy document does not hide recorded evidence. A row that lists files is taken as is.
  if (!files.length) {
    const named = new RegExp(`(?:^|BR-|/)${r.id.replace(/^BR-/, '')}(?![0-9])`);
    files = Object.keys(traces).filter(f => traces[f].some(c => c.test && (c.test.includes(r.id) || named.test(c.test.split(' ')[0])))).sort();
  }
  const calls = [];
  for (const file of files) {
    for (const c of traces[file] || []) {
      if (c.test && (c.test.includes(r.id) || c.test.includes(r.id.replace(/^BR-/, '')))) calls.push({ file, seq: c.seq, test: c.test });
    }
  }
  const tests = [...new Set(calls.map(c => `${c.file}: ${c.test}`))];
  // recorded is decided per test file: every legacy test the rule lists must have been recorded, not just one of them.
  const recordedTests = files.filter(f => recordedFiles.has(f));
  const entry = { id: r.id, legacyTests: files, recordedTests, recorded: files.length > 0 && recordedTests.length === files.length, testsNamingTheRule: tests, calls: calls.length };
  if (idCount.get(r.id) > 1) Object.assign(entry, { duplicateId: true, legacyRule: r.rule });
  return entry;
});
const latest = allResults.map(r => r.recordedAt).filter(Boolean).sort().at(-1) || today;
fs.writeFileSync(indexFile, JSON.stringify({ legacyVersion: require(path.join(legacy, 'package.json')).version, node: process.version, recordedAt: latest, files: allResults, rules: index }, null, 1) + '\n');
console.log(JSON.stringify({ files: allResults.length, ran: results.length, pass: results.reduce((a, r) => a + r.pass, 0), fail: results.reduce((a, r) => a + r.fail, 0), rules: index.length, rulesWithRecordedTests: index.filter(r => r.recorded).length, rulesNamedInATest: index.filter(r => r.testsNamingTheRule.length).length }));
fs.rmSync(work, { recursive: true, force: true });

function* walk(dir) { for (const e of fs.readdirSync(dir, { withFileTypes: true })) { const p = path.join(dir, e.name); if (e.isDirectory()) yield* walk(p); else yield p; } }
