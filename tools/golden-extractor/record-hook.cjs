// Preloaded into each legacy test process by extract.cjs (node --require). Records every HTTP call the
// scenario makes to the legacy server: method, url, request body, status, response body, and the test name.
// It changes no behaviour: the original fetch is called with the same arguments and its response is returned.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const Module = require('node:module');

const out = process.env.GOLDEN_RECORD_FILE;
let current = '(file scope)';
let seq = 0;

const origLoad = Module._load;
Module._load = function (request, parent, isMain) {
  const loaded = origLoad.apply(this, arguments);
  if (request !== 'node:test' && request !== 'test') return loaded;
  const wrap = (fn) => function (name, ...rest) {
    const i = rest.findIndex((x) => typeof x === 'function');
    if (i >= 0) {
      const body = rest[i];
      rest[i] = async function (...args) { current = typeof name === 'string' ? name : String(name); return body.apply(this, args); };
    }
    return fn.call(this, name, ...rest);
  };
  const wrapped = wrap(loaded);
  for (const k of Object.keys(loaded)) wrapped[k] = (k === 'test' || k === 'it') ? wrap(loaded[k]) : loaded[k];
  return wrapped;
};

// Credentials never enter a recording (AGENTS.md: no secret in a file), even legacy test fixtures.
const SECRET = /pass(word)?|token|secret|csrf|cookie|authorization|api[_-]?key|otp/i;
function redact(v) {
  if (Array.isArray(v)) return v.map(redact);
  if (v && typeof v === 'object') return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, SECRET.test(k) ? '<redacted>' : redact(x)]));
  return v;
}

const origFetch = globalThis.fetch;
globalThis.fetch = async function (url, init = {}) {
  const res = await origFetch(url, init);
  try {
    const u = new URL(String(url));
    if (u.hostname === '127.0.0.1') {
      const clone = res.clone();
      const type = clone.headers.get('content-type') || '';
      let body = null;
      if (type.includes('application/json')) body = await clone.json();
      let reqBody = init.body;
      if (typeof reqBody === 'string') { try { reqBody = JSON.parse(reqBody); } catch { /* keep text */ } }
      else if (reqBody !== undefined && reqBody !== null) reqBody = '<binary>';
      const line = { seq: ++seq, test: current, method: init.method || 'GET', path: u.pathname + u.search, request: redact(reqBody ?? null), status: res.status, response: redact(body ?? (type ? `<${type}>` : null)) };
      fs.appendFileSync(out, JSON.stringify(line) + '\n');
    }
  } catch (e) {
    fs.appendFileSync(out, JSON.stringify({ seq: ++seq, test: current, recordError: String(e) }) + '\n');
  }
  return res;
};
