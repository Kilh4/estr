// SEC-1 (P0-14 #3, #10): a browser tab with the shared session cookie but no CSRF token of its own is not stuck at sign-in; a write
// refused because another tab renewed the token renews it once and is sent again with the same Idempotency-Key; a corrupt tab record
// does not break the start.
import { test, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { WorkflowClient, csrfKey } from '../src/api-client.ts';

const store = new Map();
globalThis.sessionStorage = {
  getItem: k => (store.has(k) ? store.get(k) : null), setItem: (k, v) => store.set(k, String(v)), removeItem: k => store.delete(k),
};
beforeEach(() => store.clear());

function fakeApi(handler) {
  const seen = [];
  const send = async (input, init = {}) => {
    const request = input instanceof Request ? input : new Request(new URL(input, 'http://shabeel.localhost'), init);
    const entry = { key: `${request.method} ${new URL(request.url).pathname}`, csrf: request.headers.get('x-csrf-token'), idem: request.headers.get('idempotency-key') };
    seen.push(entry);
    const [status, body] = handler(entry, seen);
    return new Response(body === undefined ? null : JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
  };
  return { send, seen };
}
const me = { id: 'u1', username: 'admin', displayName: 'مدير', sessionId: 's1' };
const browser = send => new WorkflowClient({ native: false, fetch: send, baseUrl: 'http://shabeel.localhost' });

test('a tab with the live cookie and no token of its own renews the token instead of showing sign-in', async () => {
  const api = fakeApi(e => e.key === 'GET /v1/identity/me' ? [200, me]
    : e.key === 'POST /v1/identity/sessions/current/csrf' ? [200, { sessionId: 's1', csrfToken: 'fresh' }] : [404, {}]);
  const user = await browser(api.send).restore();
  assert.equal(user?.sessionId, 's1');
  assert.deepEqual(api.seen.map(e => e.key), ['GET /v1/identity/me', 'POST /v1/identity/sessions/current/csrf']);
  assert.equal(api.seen[1].csrf, null);   // the renewal is the one write sent without a token
  assert.deepEqual(JSON.parse(store.get(csrfKey)), { id: 's1', csrf: 'fresh' });
});

test('no live cookie: sign-in, and nothing is renewed', async () => {
  const api = fakeApi(() => [401, { code: 'session.unknown' }]);
  store.set(csrfKey, JSON.stringify({ id: 's0', csrf: 'old' }));
  assert.equal(await browser(api.send).restore(), null);
  assert.deepEqual(api.seen.map(e => e.key), ['GET /v1/identity/me']);
  assert.equal(store.has(csrfKey), false);
});

test('a tab whose token belongs to an older session renews it for the current one', async () => {
  store.set(csrfKey, JSON.stringify({ id: 's0', csrf: 'old' }));
  const api = fakeApi(e => e.key === 'GET /v1/identity/me' ? [200, me] : [200, { sessionId: 's1', csrfToken: 'fresh' }]);
  await browser(api.send).restore();
  assert.deepEqual(JSON.parse(store.get(csrfKey)), { id: 's1', csrf: 'fresh' });
});

test('a corrupt tab record is removed and the start goes on', async () => {
  store.set(csrfKey, '{not json');
  const api = fakeApi(e => e.key === 'GET /v1/identity/me' ? [200, me] : [200, { sessionId: 's1', csrfToken: 'fresh' }]);
  const user = await browser(api.send).restore();
  assert.equal(user?.sessionId, 's1');
  assert.deepEqual(JSON.parse(store.get(csrfKey)), { id: 's1', csrf: 'fresh' });
});

test('a write refused with 403 identity.csrf renews the token once and is sent again with the same key', async () => {
  store.set(csrfKey, JSON.stringify({ id: 's1', csrf: 'stale' }));
  const api = fakeApi((e, seen) => {
    if (e.key === 'GET /v1/identity/me') return [200, me];
    if (e.key === 'POST /v1/identity/sessions/current/csrf') return [200, { sessionId: 's1', csrfToken: 'fresh' }];
    if (e.key === 'POST /v1/diagnostics/pings') return e.csrf === 'fresh' ? [201, { id: 'p1', auditSeq: 7 }] : [403, { code: 'identity.csrf', detail: 'x' }];
    return [404, {}];
  });
  const client = browser(api.send);
  await client.restore();
  const result = await client.ping('hello');
  assert.equal(result.ping.id, 'p1');
  const pings = api.seen.filter(e => e.key === 'POST /v1/diagnostics/pings');
  assert.equal(pings.length, 2);
  assert.equal(pings[0].idem, pings[1].idem);
  assert.deepEqual(pings.map(p => p.csrf), ['stale', 'fresh']);
});

test('a second identity.csrf refusal is not retried again', async () => {
  store.set(csrfKey, JSON.stringify({ id: 's1', csrf: 'stale' }));
  const api = fakeApi(e => e.key === 'GET /v1/identity/me' ? [200, me]
    : e.key === 'POST /v1/identity/sessions/current/csrf' ? [200, { sessionId: 's1', csrfToken: 'still-bad' }]
    : [403, { code: 'identity.csrf', detail: 'انتهت صلاحية الصفحة.' }]);
  const client = browser(api.send);
  await client.restore();
  await assert.rejects(client.ping('hello'), e => e.code === 'identity.csrf');
  assert.equal(api.seen.filter(e => e.key === 'POST /v1/diagnostics/pings').length, 2);
});
