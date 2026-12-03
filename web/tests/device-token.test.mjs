// The Android app's device-session token (P0-5, owner conditions 2026-12-03): sign-out removes it, a token the server has revoked
// sends the user back to sign-in and is removed, and an empty or unreadable Keystore never stops the app (it just shows sign-in).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { WorkflowClient } from '../src/api-client.ts';
import { keystoreTokenStore, deviceTokenKey } from '../src/device-token.ts';

/** A fake SecureStorage plugin with the native method names; `broken` makes every read fail as a corrupt Keystore entry does. */
function fakePlugin({ broken = false } = {}) {
  const items = new Map();
  const calls = [];
  return {
    items, calls,
    async internalGetItem({ prefixedKey }) {
      calls.push(['get', prefixedKey]);
      if (broken) throw new Error('KeyStoreException: invalid key');
      return { data: items.has(prefixedKey) ? items.get(prefixedKey) : null };
    },
    async internalSetItem({ prefixedKey, data }) { calls.push(['set', prefixedKey]); items.set(prefixedKey, data); },
    async internalRemoveItem({ prefixedKey }) { calls.push(['remove', prefixedKey]); return { success: items.delete(prefixedKey) }; },
  };
}

/** A fake API: answers by "METHOD path"; records every request with its Authorization header. */
function fakeApi(routes) {
  const seen = [];
  const send = async (input, init = {}) => {
    const request = input instanceof Request ? input : new Request(new URL(input, 'http://10.0.2.2:18090'), init);
    const path = new URL(request.url).pathname;
    seen.push({ key: `${request.method} ${path}`, auth: request.headers.get('authorization') });
    const answer = routes[`${request.method} ${path}`];
    if (!answer) return new Response(JSON.stringify({ code: 'test.unrouted' }), { status: 404 });
    const [status, body] = answer;
    return new Response(body === undefined ? null : JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
  };
  return { send, seen };
}

const signIn = [200, {
  user: { id: '01a2', username: 'admin', displayName: 'مدير' }, sessionId: 'sid-1', csrfToken: 'csrf-1',
  deviceToken: 'device-token-1', idleMinutes: 30, absoluteExpiresAt: '2026-12-04T00:00:00Z',
}];

test('sign-in keeps the device token and only it; sign-out removes it', async () => {
  const plugin = fakePlugin();
  const api = fakeApi({ 'POST /v1/identity/sessions': signIn, 'DELETE /v1/identity/sessions/current': [204] });
  const client = new WorkflowClient({ native: true, tokens: keystoreTokenStore(plugin), fetch: api.send, baseUrl: 'http://10.0.2.2:18090' });

  await client.login('admin', 'the-password');
  assert.deepEqual([...plugin.items.entries()], [[deviceTokenKey, 'device-token-1']]);   // the token, never the password
  assert.ok(![...plugin.items.values()].some(v => v.includes('the-password')));

  await client.logout();
  assert.equal(plugin.items.size, 0);
  assert.equal(api.seen.at(-1).auth, 'Bearer device-token-1');   // the server was told, with the device token
});

test('sign-out removes the token even when the server cannot be reached', async () => {
  const plugin = fakePlugin();
  const tokens = keystoreTokenStore(plugin);
  const api = fakeApi({ 'POST /v1/identity/sessions': signIn });
  const client = new WorkflowClient({ native: true, tokens, fetch: api.send, baseUrl: 'http://10.0.2.2:18090' });
  await client.login('admin', 'x');
  await assert.rejects(client.logout());   // 404 from the fake: the server did not confirm
  assert.equal(plugin.items.size, 0);
});

test('a token the server revoked sends the user back to sign-in and is removed from the device', async () => {
  const plugin = fakePlugin();
  plugin.items.set(deviceTokenKey, 'revoked-token');
  const api = fakeApi({ 'GET /v1/identity/me': [401, { code: 'session.revoked', detail: 'انتهت الجلسة.' }] });
  const client = new WorkflowClient({ native: true, tokens: keystoreTokenStore(plugin), fetch: api.send, baseUrl: 'http://10.0.2.2:18090' });

  assert.equal(await client.restore(), null);   // null = the app shows sign-in
  assert.equal(api.seen[0].auth, 'Bearer revoked-token');
  assert.equal(plugin.items.size, 0);
});

test('a live token restores the session at launch', async () => {
  const plugin = fakePlugin();
  plugin.items.set(deviceTokenKey, 'live-token');
  const api = fakeApi({ 'GET /v1/identity/me': [200, { id: '01a2', username: 'admin', displayName: 'مدير', sessionId: 'sid-9' }] });
  const client = new WorkflowClient({ native: true, tokens: keystoreTokenStore(plugin), fetch: api.send, baseUrl: 'http://10.0.2.2:18090' });
  const user = await client.restore();
  assert.equal(user?.sessionId, 'sid-9');
  assert.equal(plugin.items.get(deviceTokenKey), 'live-token');
});

test('an empty Keystore: the app starts at sign-in without calling the server', async () => {
  const api = fakeApi({});
  const client = new WorkflowClient({ native: true, tokens: keystoreTokenStore(fakePlugin()), fetch: api.send, baseUrl: 'http://10.0.2.2:18090' });
  assert.equal(await client.restore(), null);
  assert.equal(api.seen.length, 0);
});

test('an unreadable (corrupt) Keystore entry: the app starts at sign-in and the entry is removed', async () => {
  const plugin = fakePlugin({ broken: true });
  plugin.items.set(deviceTokenKey, 'garbage');
  const api = fakeApi({});
  const client = new WorkflowClient({ native: true, tokens: keystoreTokenStore(plugin), fetch: api.send, baseUrl: 'http://10.0.2.2:18090' });
  assert.equal(await client.restore(), null);
  assert.equal(api.seen.length, 0);
  assert.deepEqual(plugin.calls.map(c => c[0]), ['get', 'remove']);
  assert.equal(plugin.items.size, 0);
});
