'use strict';
// Helpers shared by emit-cases.cjs (tested by emit-lib.test.cjs): the path language used to take a value out of a recorded
// response, and a small YAML writer. No dependency: the golden tools run with the Node that is already on the machine.
//
// PATH LANGUAGE (the same one tools/reference-calcs/verify_cases.py evaluates, so a case is checked by a second implementation):
//   a.b            key b of key a
//   a[0]           element 0                     a[-1]  last element
//   a[*].b         b of every element (a list)
//   a[code=03-100] the first element whose key `code` is the text "03-100" (numbers compare as text)
//   a.length       number of elements of a list
//   a.$keys        the keys of an object, sorted

const TOKEN = /([^.[\]]+)|\[([^\]]*)\]/g;

function tokens(path) {
  const out = [];
  for (const m of path.matchAll(TOKEN)) out.push(m[1] !== undefined ? { key: m[1] } : { sel: m[2] });
  return out;
}

function step(value, tok) {
  if (value === undefined || value === null) return undefined;
  if (tok.key !== undefined) {
    if (tok.key === 'length' && Array.isArray(value)) return value.length;
    if (tok.key === '$keys' && value && typeof value === 'object' && !Array.isArray(value)) return Object.keys(value).sort();
    return typeof value === 'object' ? value[tok.key] : undefined;
  }
  if (!Array.isArray(value)) return undefined;
  if (tok.sel === '*') return { $each: value };
  if (/^-?\d+$/.test(tok.sel)) return value.at(Number(tok.sel));
  const eq = tok.sel.indexOf('=');
  return value.find(x => x && String(x[tok.sel.slice(0, eq)]) === tok.sel.slice(eq + 1));
}

function evalPath(root, path) {
  const toks = tokens(path);
  const run = (value, i) => {
    if (i === toks.length) return value;
    if (value && value.$each) return value.$each.map(x => run(x, i));
    const next = step(value, toks[i]);
    if (next && next.$each) return toks.length === i + 1 ? next.$each : next.$each.map(x => run(x, i + 1));
    return run(next, i + 1);
  };
  return run(root, 0);
}

// ---------- YAML ----------
const PLAIN = /^[A-Za-z_][A-Za-z0-9_./-]*$/;
const RESERVED = new Set(['true', 'false', 'null', 'yes', 'no', 'on', 'off', 'y', 'n', '~']);

function scalar(v) {
  if (v === null || v === undefined) return 'null';
  if (typeof v === 'boolean' || typeof v === 'number') return String(v);
  const s = String(v);
  return PLAIN.test(s) && !RESERVED.has(s.toLowerCase()) ? s : JSON.stringify(s);
}
const key = k => scalar(k);
const isScalar = v => v === null || typeof v !== 'object';
const isFlat = v => (Array.isArray(v) ? v.every(isScalar) : v && typeof v === 'object' && Object.values(v).every(isScalar));

function flow(v) {
  if (Array.isArray(v)) return `[${v.map(scalar).join(', ')}]`;
  const parts = Object.entries(v).map(([k, x]) => `${key(k)}: ${scalar(x)}`);
  return parts.length ? `{ ${parts.join(', ')} }` : '{}';
}

function toYaml(value, indent = 0) {
  const pad = ' '.repeat(indent);
  if (isScalar(value)) return pad + scalar(value);
  if (Array.isArray(value)) {
    if (!value.length) return pad + '[]';
    return value.map(x => {
      if (isScalar(x)) return `${pad}- ${scalar(x)}`;
      if (isFlat(x) && flow(x).length < 110) return `${pad}- ${flow(x)}`;
      const inner = toYaml(x, indent + 2).slice(indent + 2);
      return `${pad}- ${inner}`;
    }).join('\n');
  }
  const entries = Object.entries(value).filter(([, v]) => v !== undefined);
  if (!entries.length) return pad + '{}';
  return entries.map(([k, v]) => {
    if (isScalar(v)) return `${pad}${key(k)}: ${scalar(v)}`;
    if (isFlat(v) && flow(v).length < 110) return `${pad}${key(k)}: ${flow(v)}`;
    if (Array.isArray(v) && !v.length) return `${pad}${key(k)}: []`;
    return `${pad}${key(k)}:\n${toYaml(v, indent + 2)}`;
  }).join('\n');
}

const snake = s => s.replace(/([a-z0-9])([A-Z])/g, '$1_$2').toLowerCase();

module.exports = { evalPath, toYaml, snake, tokens };
