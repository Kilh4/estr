'use strict';
// node --test tools/golden-extractor/redact.test.cjs   (no install needed)
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { redactString: S, redactValue: V, redactPath: P, redactHeaders: H, secretLevel, isLoopbackHost, REDACTED: R } = require('./redact.cjs');
const { scrubText } = require('./scrub.cjs');

// ZATCA-shaped samples read from the committed golden file: invoice hash (base64 SHA-256) and PIH (base64 of a hex digest).
const zatca = fs.readFileSync(path.join(__dirname, '..', '..', 'golden', 'zatca', 'sdk-spike-3.0.8', 'README.md'), 'utf8');
const [INVOICE_HASH, PIH] = [...zatca.matchAll(/`([A-Za-z0-9+/]{40,}={0,2})`/g)].map(m => m[1]);
const UUID = '3f2b8c1e-9d4a-4e6b-8a1c-5d7e9f0a2b3c';
const HEX32 = '9f86d081884c7d659a2feaa0c55ad015';
const RANDOM_TOKEN = 'qT7xZp3LmV9aRk2WcN8yHb5JdF1sGe4U';

test('the ZATCA samples were really found in golden/zatca', () => {
  assert.equal(INVOICE_HASH.length, 44);
  assert.ok(PIH.length > 80);
});

test('B1: Authorization is redacted to end of line, Basic like Bearer', () => {
  assert.equal(S('Authorization: Basic YWRtaW46aHVudGVyMg=='), `Authorization: ${R}`);
  assert.equal(S('Authorization: Bearer abcdefgh12345'), `Authorization: ${R}`);
  assert.equal(S('x\nAuthorization: Basic YWRtaW46aHVudGVyMg==\ny'), `x\nAuthorization: ${R}\ny`);
  assert.equal(S('{"Authorization":"Basic YWRtaW46aHVudGVyMg=="}'), `{"Authorization":"${R}"}`);
  assert.equal(S('use Basic YWRtaW46aHVudGVyMg== here'), `use Basic ${R} here`);
  assert.equal(S('send Bearer abcdefgh12345 now'), `send Bearer ${R} now`);
  assert.equal(S('Basic information about the project'), 'Basic information about the project');
  assert.equal(JSON.stringify(V({ headers: { Authorization: 'Basic YWRtaW46aHVudGVyMg==' } })), `{"headers":{"Authorization":"${R}"}}`);
  assert.deepEqual(H({ Authorization: 'Basic YWRtaW46aHVudGVyMg==' }), { authorization: R });
});

test('B2: JSON text inside a string, plain and escaped', () => {
  assert.equal(V({ body: '{"password":"hunter2","name":"Ali"}' }).body, `{"password":"${R}","name":"Ali"}`);
  assert.equal(V({ body: '{\\"password\\":\\"hunter2\\",\\"name\\":\\"Ali\\"}' }).body, `{\\"password\\":\\"${R}\\",\\"name\\":\\"Ali\\"}`);
  assert.equal(S('{\\\\"password\\\\":\\\\"hunter2\\\\"}'), `{\\\\"password\\\\":\\\\"${R}\\\\"}`);
  assert.equal(S('{"pin":1234}'), `{"pin":${R}}`);
});

test('B2: URL-encoded pairs in bodies and paths keep their encoding', () => {
  assert.equal(S('user=ali&password%3Dhunter2&x=1'), `user=ali&password%3D${R}&x=1`);
  assert.equal(S('a%3D1%26token%3Dabc123'), `a%3D1%26token%3D${R}`);
  assert.equal(S('password%253Dhunter2'), `password%253D${R}`);
  assert.equal(P('/api/x?q=password%3Dhunter2&month=2026-01'), `/api/x?q=${R}&month=2026-01`);
  assert.equal(P('/api/x?pass%77ord=hunter2&month=2026-01'), `/api/x?pass%77ord=${R}&month=2026-01`);
  assert.equal(P('/api/x?token=abc&month=2026-01'), `/api/x?token=${R}&month=2026-01`);
  assert.equal(P('/api/screens/s1/records/12/action?month=2026-01'), '/api/screens/s1/records/12/action?month=2026-01');
});

test('B3: more secret keys, and userinfo in URLs', () => {
  for (const k of ['accessKey', 'signingKey', 'secretKey', 'privateKey', 'apiKey', 'x-api-key', 'jwt', 'sid', 'sessionId', 'mfaCode', 'otpCode',
    'verificationCode', 'recoveryCode', 'salt', 'dsn', 'connectionString', 'refreshToken', 'csrfToken', 'set-cookie', 'password', 'pin']) {
    assert.equal(secretLevel(k), 2, k);
    assert.equal(V({ [k]: 'abc12345' })[k], R, k);
  }
  for (const k of ['code', 'accountCode', 'costCode', 'key', 'lookupKey', 'amount', 'name', 'opening', 'mapping', 'recoveryAmount', 'id']) {
    assert.equal(secretLevel(k), 0, k);
    assert.equal(V({ [k]: 'ABC-123' })[k], 'ABC-123', k);
  }
  assert.equal(V({ auth: 'basic' }).auth, R);
  assert.equal(V({ mfa: 'totp' }).mfa, R);
  assert.equal(S('postgres://app:s3cretPw@db.local:5432/estr'), `postgres://${R}@db.local:5432/estr`);
  assert.equal(S('http://127.0.0.1:3000/api/x'), 'http://127.0.0.1:3000/api/x');
  assert.equal(S('connectionString=Host=db;Password=abc123'), `connectionString=${R};Password=${R}`);
});

test('B3: base64 that decodes to a secret pair is redacted', () => {
  const b64 = Buffer.from('{"password":"hunter2"}').toString('base64');
  assert.equal(S(`blob ${b64} end`), `blob ${R} end`);
  assert.equal(S('blob SGVsbG8gd29ybGQ= end'), 'blob SGVsbG8gd29ybGQ= end');
});

test('B5: business numbers under keys that merely mention a secret word stay', () => {
  const v = { passwordPolicy: { minLength: 8, maxAgeDays: 90 }, passwordMinLength: 12, tokenExpiry: 3600, sessionCount: 3, pass: 4, fail: 0, mustChangePassword: false };
  assert.deepEqual(V(v), v);
  assert.deepEqual(V({ pin: 1234, otp: 998877, password: 12345678, secret: 7 }), { pin: R, otp: R, password: R, secret: R });
  assert.equal(S('passwordMinLength=12&tokenExpiry=3600&sessionCount=3'), 'passwordMinLength=12&tokenExpiry=3600&sessionCount=3');
  assert.equal(S('pin=1234'), `pin=${R}`);
});

test('B5: hashes and ids are exempt in non-secret contexts and redacted under secret ones', () => {
  for (const [k, v] of [['invoiceHash', INVOICE_HASH], ['pih', PIH], ['hash', INVOICE_HASH], ['reference', RANDOM_TOKEN], ['number', RANDOM_TOKEN], ['id', RANDOM_TOKEN], ['code', RANDOM_TOKEN], ['uuid', UUID]]) {
    assert.equal(V({ [k]: v })[k], v, k);
  }
  for (const v of [UUID, HEX32, UUID.toUpperCase(), `${HEX32}${HEX32}`]) assert.equal(V({ note: v }).note, v);
  assert.equal(S(`invoice hash: ${INVOICE_HASH}`), `invoice hash: ${INVOICE_HASH}`);
  assert.equal(S(`PIH: ${PIH}`), `PIH: ${PIH}`);
  assert.equal(V({ secret: INVOICE_HASH }).secret, R);
  assert.equal(V({ token: PIH }).token, R);
  assert.equal(V({ apiKey: UUID }).apiKey, R);
  assert.equal(V({ note: RANDOM_TOKEN }).note, R);
  assert.equal(S(`value ${RANDOM_TOKEN} end`), `value ${R} end`);
  assert.equal(V({ items: [{ invoiceHash: INVOICE_HASH }] }).items[0].invoiceHash, INVOICE_HASH);
});

test('JWT anywhere, and the archive regex keys', () => {
  const jwt = 'eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjMifQ.SflKxwRJSMeKKF2QT4fwpMeJf36';
  assert.equal(S(`x ${jwt} y`), `x ${R} y`);
  assert.equal(V({ note: jwt }).note, R);
  for (const k of ['password', 'userToken', 'secret', 'csrfToken', 'cookie', 'Authorization', 'api_key', 'otp']) assert.equal(V({ [k]: 'v1' })[k], R, k);
});

test('real golden data is untouched: amounts, ids, names, dates, Arabic, booleans, nulls', () => {
  const row = { amount: '1500.0000', balanceHalalas: 150000, id: 17, code: '03-CONC', accountCode: '1100', name: 'مدير الاختبار', createdAt: '2026-11-17T06:18:51.652Z',
    status: 'approved', active: true, none: null, empty: '', recoveryAmount: '250.00', recoveryBp: 1000, path: '/api/screens/s5868202/from/s5a36c63/9', month: '2026-01' };
  assert.deepEqual(V(row), row);
  assert.equal(S('/api/screens/s5868202/records/12/fulfillment'), '/api/screens/s5868202/records/12/fulfillment');
});

test('idempotent, and loopback only', () => {
  const v = { password: 'x', body: '{"pin":1,"n":"a"}', h: 'Authorization: Basic YWRtaW46aHVudGVyMg==' };
  assert.deepEqual(V(V(v)), V(v));
  assert.equal(S(S(v.h)), S(v.h));
  assert.deepEqual(['127.0.0.1', 'localhost', '[::1]', 'example.com', '127.0.0.1.evil.com'].map(isLoopbackHost), [true, true, true, false, false]);
});

test('scrub.cjs: jsonl line round trip is byte-identical when nothing is secret, and redacts a path query', () => {
  const clean = JSON.stringify({ seq: 1, test: 't', method: 'GET', path: '/api/x?month=2026-01', request: null, status: 200, response: { amount: '1.0000' } }) + '\n';
  assert.equal(scrubText('a.jsonl', clean), clean);
  const dirty = JSON.stringify({ seq: 1, path: '/api/x?token=abc', request: { password: 'p' }, response: { csrfToken: 'z' } }) + '\n';
  assert.equal(scrubText('a.jsonl', dirty), JSON.stringify({ seq: 1, path: `/api/x?token=${R}`, request: { password: R }, response: { csrfToken: R } }) + '\n');
});

test('C1: Bearer and Basic are case-insensitive', () => {
  assert.equal(S('sent basic YWRtaW46aHVudGVyMg== ok'), `sent basic ${R} ok`);
  assert.equal(S('sent BASIC YWRtaW46aHVudGVyMg== ok'), `sent BASIC ${R} ok`);
  assert.equal(S('sent bearer abcdefgh12345 ok'), `sent bearer ${R} ok`);
  assert.equal(S('basic information about the project'), 'basic information about the project');
});

test('C2: closing brackets and quotes before the separator, and Arabic labels', () => {
  assert.equal(S('(Password): hunter2'), `(Password): ${R}`);
  assert.equal(S('[token] = abc123'), `[token] = ${R}`);
  assert.equal(S('"password") = hunter2'), `"password") = ${R}`);
  assert.equal(S('كلمة المرور: hunter2'), `كلمة المرور: ${R}`);
  assert.equal(S('كلمة السر=hunter2'), `كلمة السر=${R}`);
  assert.equal(S('الرمز السري : 998877'), `الرمز السري : ${R}`);
  assert.equal(S('رمز التحقق: 123456'), `رمز التحقق: ${R}`);
  assert.equal(S('(كلمة المرور): hunter2'), `(كلمة المرور): ${R}`);
  assert.equal(S('كلمة المرور يجب أن تكون طويلة'), 'كلمة المرور يجب أن تكون طويلة');
  assert.equal(S('الدفعة الأولى: 5000'), 'الدفعة الأولى: 5000');
});

test('C3: percent-encoded letters inside a key in text keep their encoding', () => {
  assert.equal(S('pass%77ord=hunter2'), `pass%77ord=${R}`);
  assert.equal(S('pass%77ord%3Dhunter2'), `pass%77ord%3D${R}`);
  assert.equal(S('a=1&%74oken=abc123&b=2'), `a=1&%74oken=${R}&b=2`);
  assert.equal(S('a=1&b%3D2'), 'a=1&b%3D2');
});

test('R1: brackets inside the quotes around a key', () => {
  assert.equal(S('"(Password)": "hunter2"'), `"(Password)": "${R}"`);
  assert.equal(S('{"[token]":"abc123"}'), `{"[token]":"${R}"}`);
  assert.equal(S('{\\"(password)\\":\\"hunter2\\"}'), `{\\"(password)\\":\\"${R}\\"}`);
});

test('R2: a double-encoded = after an = in free text', () => {
  assert.equal(S('x=password%253Dhunter2'), `x=password%253D${R}`);
  assert.equal(S('x=password%3Dhunter2'), `x=password%3D${R}`);
  assert.equal(S('a=1&x=token%253Dabc123&b=2'), `a=1&x=token%253D${R}&b=2`);
  assert.equal(S('x=1&y=2'), 'x=1&y=2');
});
