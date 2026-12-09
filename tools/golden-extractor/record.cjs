'use strict';
// Preloaded into every legacy test process (NODE_OPTIONS=--require). Records each HTTP call the legacy tests make against the
// legacy server, with the test that made it, so golden cases are written from what ESTR 5.0 really answered — never from memory.
// It changes no behaviour: the original fetch runs and its response is returned untouched (cloned for reading).
// Nothing secret is written: bodies, query strings and text pass through redact.cjs first, and only loopback calls are recorded
// (anything else is counted in <test>.skipped, never written).
const fs = require('node:fs');
const path = require('node:path');
const Module = require('node:module');
const { redactValue, redactPath, redactString, isLoopbackHost } = require('./redact.cjs');

const outDir = process.env.ESTR_TRACE_DIR;
if (outDir) {
  const testFile = path.basename(process.argv.find(a => a.endsWith('.test.cjs')) || 'unknown');
  const file = path.join(outDir, testFile.replace(/\.test\.cjs$/, '') + '.jsonl');
  let seq = 0;
  let current = '';
  let skipped = 0;
  const write = obj => fs.appendFileSync(file, JSON.stringify(obj) + '\n');

  // Name of the running test: wrap node:test's test()/t.test() callbacks.
  const wrapTest = original => function wrapped(...args) {
    const fnIndex = args.findIndex(a => typeof a === 'function');
    const name = typeof args[0] === 'string' ? args[0] : '';
    if (fnIndex >= 0) {
      const fn = args[fnIndex];
      args[fnIndex] = async function (t, ...rest) {
        const previous = current;
        current = previous ? `${previous} > ${name}` : name;
        if (t && typeof t.test === 'function' && !t.test.__estr) { const inner = t.test.bind(t); t.test = wrapTest(inner); t.test.__estr = true; }
        try { return await fn.call(this, t, ...rest); } finally { current = previous; }
      };
    }
    return original.apply(this, args);
  };
  const load = Module._load;
  let patched;
  Module._load = function (request, parent, isMain) {
    const exported = load.apply(this, arguments);
    if (request === 'node:test' || request === 'test') {
      if (!patched) {
        patched = wrapTest(exported);
        Object.assign(patched, exported);
        patched.test = patched;
        patched.it = wrapTest(exported.it);
      }
      return patched;
    }
    return exported;
  };

  // Who made the call. The tests keep one client per user; a client is told apart by the session cookie (or bearer token) it sends.
  // Only the login name is written, never the cookie or the token: the map lives in memory and is discarded with the process.
  const sessionOwner = new Map();
  const headerOf = (init, name) => {
    const h = init.headers || {};
    const key = Object.keys(h).find(k => k.toLowerCase() === name);
    return key ? String(h[key]) : '';
  };
  const callerOf = init => {
    const cookie = headerOf(init, 'cookie');
    if (cookie) return sessionOwner.get(cookie) || 'unknown-session';
    return headerOf(init, 'authorization') ? 'bearer-token' : 'anonymous';
  };

  const original = globalThis.fetch;
  globalThis.fetch = async function (input, init = {}) {
    const url = typeof input === 'string' ? input : input.url;
    const actor = callerOf(init);
    const response = await original(input, init);
    try {
      const u = new URL(url);
      if (!isLoopbackHost(u.hostname)) { skipped++; fs.writeFileSync(file.replace(/\.jsonl$/, '.skipped'), String(skipped)); return response; }
      const clone = response.clone();
      const type = clone.headers.get('content-type') || '';
      let body;
      if (type.includes('application/json')) body = await clone.json();
      else body = { $nonJson: type, bytes: (await clone.arrayBuffer()).byteLength };
      let request = init.body;
      if (typeof request === 'string') { try { request = JSON.parse(request); } catch { /* keep text */ } }
      else if (request !== undefined) request = { $nonJson: true };
      const setCookie = response.headers.get('set-cookie');
      const isLogin = u.pathname === '/api/login' && request && typeof request === 'object' && typeof request.username === 'string';
      if (isLogin && setCookie && response.status === 200) sessionOwner.set(setCookie.split(';')[0], request.username);
      write({ seq: ++seq, test: redactString(current), actor: redactString(isLogin ? request.username : actor), method: (init.method || 'GET').toUpperCase(), path: redactPath(u.pathname + u.search), request: redactValue(request), status: response.status, response: redactValue(body) });
    } catch (e) {
      write({ seq: ++seq, test: current, error: redactString(String(e)) });
    }
    return response;
  };
}
