import { test, expect } from '@playwright/test';

// WEB-1 (P0-14 #6, #7), against a fake API (page.route): the browser behaviour after a sign-out the server did not hear, and an
// answer that arrives after the session ended in this tab. The real-stack sign-out paths are in diagnostics.browser.mjs.
const request = {
  id: 'd0f3db15-417d-418c-92a5-a7b76ce27fe0', documentRef: 'REQ-LATE', documentTypeName: 'طلب اعتماد',
  amount: '100.00', currency: 'SAR', currencyName: 'ريال', requestedAt: '2026-01-01T10:00:00Z', statusName: 'بانتظار الاعتماد', pendingStep: 1, pendingStepName: 'مراجعة'
};
const name = 'مستخدم الاختبار';

async function fakeApi(page, handlers) {
  const state = { signedIn: false };
  await page.route('**/v1/**', async route => {
    const path = new URL(route.request().url()).pathname;
    const method = route.request().method();
    const custom = handlers[method + ' ' + path];
    if (custom) return custom(route, state);
    if (path === '/v1/identity/sessions' && method === 'POST') {
      state.signedIn = true;
      return route.fulfill({ json: { csrfToken: 'test-csrf', sessionId: 'test-session', user: { displayName: name } } });
    }
    if (path === '/v1/identity/me') {
      return state.signedIn ? route.fulfill({ json: { sessionId: 'test-session', displayName: name } })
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
  state.signedIn = false;
  await fillSignIn(page);                                   // the screen is not stuck busy: signing in again works
  await expect.poll(() => inboxCalls).toBe(3);
  release();
  await page.waitForTimeout(300);                           // let the old session's late answer land
  await expect(page.getByText('REQ-LATE')).toHaveCount(0);
  await expect(page.getByText(name)).toBeVisible();
});
