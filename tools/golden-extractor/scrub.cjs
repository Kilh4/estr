'use strict';
// Applies the recorder's redaction rule (redact.cjs) to files already on disk, in place.
//   node tools/golden-extractor/scrub.cjs <dir> [--check]
// .jsonl: each line parsed, redacted, re-serialised. .json: parsed and re-serialised with the indent it had. Anything else (.tap, .md):
// text redaction. --check changes nothing and exits 1 if a file would change.
const fs = require('node:fs');
const path = require('node:path');
const { redactValue, redactPath, redactString } = require('./redact.cjs');

const redactCall = o => {
  const r = redactValue(o);
  if (typeof o.path === 'string') r.path = redactPath(o.path);
  return r;
};
const jsonl = text => text.split('\n').map(l => (l.trim() ? JSON.stringify(redactCall(JSON.parse(l))) : l)).join('\n');
const json = text => {
  const indent = /^\{\n( +)"/.exec(text);
  return JSON.stringify(redactValue(JSON.parse(text)), null, indent ? indent[1].length : undefined) + (text.endsWith('\n') ? '\n' : '');
};
const scrubText = (file, text) => (file.endsWith('.jsonl') ? jsonl(text) : file.endsWith('.json') ? json(text) : redactString(text));

function* walk(dir) { for (const e of fs.readdirSync(dir, { withFileTypes: true })) { const p = path.join(dir, e.name); if (e.isDirectory()) yield* walk(p); else yield p; } }

if (require.main === module) {
  const [dir, flag] = process.argv.slice(2);
  if (!dir) { console.error('usage: node scrub.cjs <dir> [--check]'); process.exit(2); }
  let changed = 0, files = 0;
  for (const f of walk(path.resolve(dir))) {
    if (!/\.(jsonl|json|tap|md|txt)$/.test(f)) continue;
    files++;
    const before = fs.readFileSync(f, 'utf8'), after = scrubText(f, before);
    if (after !== before) { changed++; if (flag !== '--check') fs.writeFileSync(f, after); }
  }
  console.log(JSON.stringify({ files, changed, mode: flag === '--check' ? 'check' : 'write' }));
  process.exit(flag === '--check' && changed ? 1 : 0);
}
module.exports = { scrubText };
