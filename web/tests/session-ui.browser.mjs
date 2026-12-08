import { test, expect } from '@playwright/test';

// WEB-1 (P0-14 #6, #7), against a fake API (page.route): the browser behaviour after a sign-out the server did not hear, and an
// answer that arrives after the session ended in this tab. The real-stack sign-out paths are in diagnostics.browser.mjs.
const request = {
  id: 'd0f3db15-417d-418c-92a5-a7b76ce27fe0', documentRef: 'REQ-LATE', documentTypeName: 'طلب اعتماد',
  amount: '100.00', currency: 'SAR', currencyName: 'ريال', requestedAt: '2026-01-01T10:00:00Z', statusName: 'بانتظار الاعتماد', pendingStep: 1, pendingStepName: 'مراجعة'
};
const name = 'مستخدم الاختبار';

// Like the server: one session cookie shared by the browser (`state.session`), a CSRF token per session checked on every write sent
// with a live cookie (the sign-in too), and the renewal endpoint that needs none (SEC-1).
async function fakeApi(page, handlers) {
  const state = { signedIn: false, session: null, csrf: null, count: 0, deletes: 0 };
  const csrfOk = route => !state.signedIn || route.request().headers()['x-csrf-token'] === state.csrf;
  const refused = route => route.fulfill({ status: 403, contentType: 'application/problem+json', json: { status: 403, code: 'identity.csrf', title: 'csrf' } });
  await page.route('**/v1/**', async route => {
    const path = new URL(route.request().url()).pathname;
    const method = route.request().method();
    const custom = handlers[method + ' ' + path];
    if (custom && (await custom(route, state)) !== 'default') return;   // a handler returns 'default' to answer like the server
    if (path === '/v1/identity/sessions' && method === 'POST') {
      if (!csrfOk(route)) return refused(route);
      if (route.request().postDataJSON().password === 'wrong') {
        return route.fulfill({ status: 401, contentType: 'application/problem+json', json: { status: 401, code: 'identity.login_failed', title: 'failed', detail: 'اسم المستخدم أو كلمة المرور غير صحيحة.' } });
      }
      state.count++;
      Object.assign(state, { signedIn: true, session: 'session-' + state.count, csrf: 'csrf-' + state.count });
      return route.fulfill({ json: { csrfToken: state.csrf, sessionId: state.session, user: { displayName: name } } });
    }
    if (path === '/v1/identity/sessions/current/csrf' && method === 'POST') {
      if (!state.signedIn) return route.fulfill({ status: 401, contentType: 'application/problem+json', json: { status: 401, code: 'session.unknown', title: 'unknown' } });
      state.csrf = state.csrf + '-renewed';
      return route.fulfill({ json: { csrfToken: state.csrf, sessionId: state.session } });
    }
    if (/^\/v1\/identity\/sessions\/session-/.test(path) && method === 'DELETE') {
      state.deletes++;
      if (!state.signedIn) return route.fulfill({ status: 401, contentType: 'application/problem+json', json: { status: 401, code: 'session.unknown', title: 'unknown' } });
      if (!csrfOk(route)) return refused(route);
      if (path.endsWith('/' + state.session)) state.signedIn = false;
      state.ended = [...(state.ended ?? []), path.split('/').pop()];
      return route.fulfill({ status: 204 });
    }
    if (path === '/v1/identity/sessions/current' && method === 'DELETE') {
      state.deletes++;
      if (!csrfOk(route)) return refused(route);
      state.signedIn = false;
      return route.fulfill({ status: 204 });
    }
    if (path === '/v1/identity/me') {
      return state.signedIn ? route.fulfill({ json: { sessionId: state.session, displayName: name } })
        : route.fulfill({ status: 401, contentType: 'application/problem+json', json: { status: 401, code: 'session.unknown', title: 'unknown' } });
    }
    if (path === '/v1/workflow/inbox') return route.fulfill({ json: { requests: [] } });
    throw new Error('Unexpected API route: ' + method + ' ' + path);
  });
  return state;
}

async function signIn(page) {
  await page.goto('/');
  await fillSignIn(page);
}

/** The sign-in form only, without reloading the page (a reload would reset the state under test). */
async function fillSignIn(page) {
  await page.getByLabel('اسم المستخدم').fill('tester');
  await page.getByLabel('كلمة المرور').fill('fixture-only');
  await page.getByRole('button', { name: 'دخول', exact: true }).click();
  await expect(page.getByText(name)).toBeVisible();
}

test('(mocked API) a sign-out the server did not hear still clears the screen and says so (P0-14 #6)', async ({ page }) => {
  await fakeApi(page, { 'DELETE /v1/identity/sessions/current': route => route.abort() });
  await signIn(page);
  await page.getByRole('button', { name: 'خروج' }).click();
  await expect(page.getByRole('heading', { name: 'تسجيل الدخول' })).toBeVisible();
  await expect(page.getByText(name)).toHaveCount(0);
  await expect(page.getByRole('alert')).toContainText('تعذّر إبلاغ الخادم');
});

test('(mocked API) after the session ends in this tab mid-request, a new sign-in works and the late answer stays out of it (P0-14 #7)', async ({ page }) => {
  let release;
  const held = new Promise(resolve => { release = resolve; });
  let inboxCalls = 0;
  const state = await fakeApi(page, {
    'GET /v1/workflow/inbox': async route => {
      inboxCalls++;
      if (inboxCalls !== 2) return route.fulfill({ json: { requests: [] } });
      await held;   // the old session's reload answers only after a new sign-in
      return route.fulfill({ json: { requests: [request] } });
    }
  });
  await signIn(page);
  await page.getByRole('button', { name: 'تحديث' }).click();
  await expect.poll(() => inboxCalls).toBe(2);
  state.signedIn = false;                                   // another tab signed out: /me now answers 401
  await page.evaluate(() => window.dispatchEvent(new Event('focus')));
  await expect(page.getByRole('heading', { name: 'تسجيل الدخول' })).toBeVisible();
  await fillSignIn(page);                                   // the screen is not stuck busy: signing in again works (a new session id)
  await expect(page.getByText('لا توجد طلبات تنتظر قرارك.')).toBeVisible();   // the new session's own inbox is on screen
  const late = page.waitForResponse(r => new URL(r.url()).pathname === '/v1/workflow/inbox');
  release();
  await (await late).finished();                            // the old session's late answer has reached the page
  await page.evaluate(() => new Promise(resolve => setTimeout(resolve, 50)));
  await expect(page.getByText('REQ-LATE')).toHaveCount(0);
  await expect(page.getByText(name)).toBeVisible();
});

test('(mocked API) a wrong password after an unheard sign-out ends nothing; signing in then ends the old session (WEB-1 F-1, N-1)', async ({ page }) => {
  let aborted = false;
  const state = await fakeApi(page, {
    'DELETE /v1/identity/sessions/current': (route, st) => {
      if (!aborted) { aborted = true; st.deletes++; return route.abort(); }
      return 'default';
    }
  });
  await signIn(page);
  const first = state.session;
  await page.getByRole('button', { name: 'خروج' }).click();
  await expect(page.getByRole('alert')).toContainText('تعذّر إبلاغ الخادم');
  await page.getByLabel('اسم المستخدم').fill('tester');
  await page.getByLabel('كلمة المرور').fill('wrong');
  await page.getByRole('button', { name: 'دخول', exact: true }).click();
  await expect(page.getByRole('alert')).toContainText('غير صحيحة');
  expect(state.session).toBe(first);                        // a wrong password ends nothing (N-1)
  expect(state.signedIn).toBe(true);
  await fillSignIn(page);                                   // the cookie is still live and this tab has no token for it
  expect(state.session).not.toBe(first);
  await expect.poll(() => state.ended).toEqual([first]);    // the forgotten session is ended once the new sign-in succeeded
});

test('(mocked API) a write refused because another tab signed in as someone else is not resent as that user (WEB-1 F-2)', async ({ page }) => {
  const state = await fakeApi(page, {});
  await signIn(page);
  Object.assign(state, { session: 'session-other', csrf: 'csrf-other' });   // another tab signed in: the shared cookie changed
  await page.getByRole('button', { name: 'خروج' }).click();
  await expect(page.getByRole('heading', { name: 'تسجيل الدخول' })).toBeVisible();
  await expect(page.getByRole('alert')).toHaveCount(0);     // the refusal was read as the session being replaced, not as a failure (N-4)
  expect(state.deletes).toBe(1);                            // refused once, never replayed with the other session's token
  expect(state.signedIn).toBe(true);                        // the other tab's user is still signed in
});

test('(mocked API) a corrupted tab record is dropped and the live session gets a fresh token, not an error (P0-14 #10)', async ({ page }) => {
  const state = await fakeApi(page, {});
  Object.assign(state, { signedIn: true, session: 'session-live', csrf: 'csrf-live' });   // the cookie of an earlier sign-in
  await page.addInitScript(() => sessionStorage.setItem('estr.web.csrf', '{not json'));
  await page.goto('/');
  await expect(page.getByText(name)).toBeVisible();
  await expect(page.getByRole('alert')).toHaveCount(0);
  const saved = await page.evaluate(() => JSON.parse(sessionStorage.getItem('estr.web.csrf') ?? 'null'));
  expect(saved).toEqual({ id: 'session-live', csrf: 'csrf-live-renewed' });
});
