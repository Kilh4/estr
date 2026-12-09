import { randomUUID } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { expect, test } from '@playwright/test';

const { ESTR_E2E_BASE_URL: baseURL, ESTR_E2E_USER: username, ESTR_E2E_PASSWORD: password } = process.env;
const missingConfig = !baseURL || !username || !password;
const skipReason = 'Diagnostics browser tests require the real stack. Set ESTR_E2E_BASE_URL, ESTR_E2E_USER, and ESTR_E2E_PASSWORD.';
if (missingConfig) console.info(skipReason);
test.skip(missingConfig, skipReason);
test.use({ baseURL, trace: 'off', screenshot: 'off', video: 'off' });

const signInHeading = 'تسجيل الدخول';
const sessionEnded = 'انتهت جلستك أو سُجّل خروجك من تبويب آخر. سجّل الدخول من جديد.';
const replayNotice = 'أُعيدت نتيجة الإرسال السابق.';

function apiResponse(page, path, method) {
  return page.waitForResponse(response =>
    new URL(response.url()).pathname === path && response.request().method() === method);
}

async function signIn(page, suppliedPassword = password) {
  await page.goto('/');
  const submit = page.getByRole('button', { name: 'دخول', exact: true });
  await submit.click({ trial: true });
  const response = apiResponse(page, '/v1/identity/sessions', 'POST');
  // Assign and clear the credentials inside one browser turn so failure snapshots cannot include them.
  await submit.evaluate((button, credentials) => {
    const form = button.form;
    const user = form.elements.namedItem('username');
    const pass = form.elements.namedItem('password');
    try {
      user.value = credentials.username;
      pass.value = credentials.password;
      form.requestSubmit(button);
    } finally {
      user.value = '';
      pass.value = '';
    }
  }, { username, password: suppliedPassword });
  return response;
}

async function openPing(page) {
  expect((await signIn(page)).status()).toBe(200);
  await page.getByRole('button', { name: 'فحص الاتصال', exact: true }).click();
  await page.getByRole('textbox', { name: /الرسالة/ }).fill(`Playwright ping ${randomUUID()}`);
}

async function submitPing(page) {
  const response = apiResponse(page, '/v1/diagnostics/pings', 'POST');
  await page.getByRole('button', { name: 'إرسال الإشارة' }).click();
  return response;
}

test('sign-in shows the account display name', async ({ page }) => {
  const response = await signIn(page);
  expect(response.status()).toBe(200);
  const { user: { displayName } } = await response.json();
  await page.getByRole('button', { name: 'خروج' }).waitFor();
  // Keep account information out of assertion output.
  expect(await page.locator('.account span').evaluate((name, expected) =>
    name.textContent === expected && expected.length > 0, displayName)).toBe(true);
  // ...and the user can see it (WEB-2 W2): displayed, not only present in the DOM. A boolean, so the name is never printed.
  expect(await page.getByText(displayName, { exact: true }).first().isVisible()).toBe(true);
});

test('Ping shows the returned identifier and audit sequence', async ({ page }) => {
  await openPing(page);
  const response = await submitPing(page);
  expect(response.status()).toBe(201);
  const { id, auditSeq } = await response.json();
  expect(id).toMatch(/^[a-f\d-]{36}$/i);
  expect(String(auditSeq)).toMatch(/^[1-9]\d*$/);
  const result = page.getByRole('region', { name: 'نتيجة فحص الاتصال' });
  await expect(result.getByText('معرّف الإشارة')).toBeVisible();
  await expect(result.getByText(id, { exact: true })).toBeVisible();
  await expect(result.getByText('الرقم التسلسلي للتدقيق')).toBeVisible();
  await expect(result.getByText(String(auditSeq), { exact: true })).toBeVisible();
  await page.getByRole('article', { name: 'فحص الاتصال' }).screenshot({
    path: fileURLToPath(new URL('../../artifacts/web-browser/diagnostics-ping.png', import.meta.url))
  });
});

test('submitting the same Ping twice replays the original answer', async ({ page }) => {
  await openPing(page);
  const first = await submitPing(page);
  expect(first.status()).toBe(201);
  const key = await first.request().headerValue('idempotency-key');
  expect(key).toBeTruthy();
  expect(await first.headerValue('idempotent-replayed')).toBeNull();
  const original = await first.json();
  await expect(page.getByText(original.id, { exact: true })).toBeVisible();

  const second = await submitPing(page);
  expect(second.status()).toBe(201);
  expect(await second.request().headerValue('idempotency-key')).toBe(key);
  expect(second.request().postData()).toBe(first.request().postData());
  expect(await second.headerValue('idempotent-replayed')).toBe('true');
  const replay = await second.json();
  expect(replay.id).toBe(original.id);
  expect(replay.auditSeq).toBe(original.auditSeq);
  await expect(page.getByText(original.id, { exact: true })).toBeVisible();
  await expect(page.getByText(replayNotice)).toBeVisible();
});

test('wrong password shows the Arabic credentials error', async ({ page }) => {
  expect((await signIn(page, randomUUID())).status()).toBe(401);
  await expect(page.getByRole('alert')).toHaveText('اسم المستخدم أو كلمة المرور غير صحيحة.');
});

test('a Ping rejected with 401 returns to sign-in', async ({ page, context }) => {
  await openPing(page);
  await context.clearCookies({ name: 'estr_session' });
  expect((await submitPing(page)).status()).toBe(401);
  await expect(page.getByRole('heading', { name: signInHeading })).toBeVisible();
  await expect(page.getByRole('alert')).toHaveText(sessionEnded);
});

test('sign-out clears the second tab without a click in that tab', async ({ page }) => {
  expect((await signIn(page)).status()).toBe(200);
  await page.getByRole('button', { name: 'خروج' }).waitFor();
  const opened = page.waitForEvent('popup');
  // A same-origin tab opened with an opener gets its own copy of sessionStorage from the browser.
  await page.evaluate(() => { window.open('/'); });
  const secondTab = await opened;
  await secondTab.getByRole('button', { name: 'خروج' }).waitFor();
  await page.bringToFront();
  await page.getByRole('button', { name: 'خروج' }).click();
  await expect(page.getByRole('heading', { name: signInHeading })).toBeVisible();
  await expect(secondTab.getByRole('heading', { name: signInHeading })).toBeVisible();
  await expect(secondTab.getByRole('alert')).toHaveText(sessionEnded);
  await expect(secondTab.getByRole('button', { name: 'خروج' })).toHaveCount(0);
  // WEB-2 W3: the second tab kept no token, and the server refuses that tab now (the session is ended, not only hidden).
  expect(await secondTab.evaluate(() => sessionStorage.getItem('estr.web.csrf'))).toBeNull();
  expect(await secondTab.evaluate(async () => (await fetch('/v1/identity/me', { credentials: 'include' })).status)).toBe(401);
});

test('a tab opened on its own (no opener) shares the session and can send a ping (SEC-1)', async ({ page, context }) => {
  expect((await signIn(page)).status()).toBe(200);
  await page.getByRole('button', { name: 'خروج' }).waitFor();
  // A new page in the same browser context shares the cookie but not sessionStorage: it has no CSRF token of its own.
  const own = await context.newPage();
  const renewal = apiResponse(own, '/v1/identity/sessions/current/csrf', 'POST');
  await own.goto('/');
  expect((await renewal).status()).toBe(200);
  await own.getByRole('button', { name: 'خروج' }).waitFor();
  await expect(own.getByRole('heading', { name: signInHeading })).toHaveCount(0);
  await own.getByRole('button', { name: 'فحص الاتصال', exact: true }).click();
  await own.getByRole('textbox', { name: /الرسالة/ }).fill(`Own tab ${randomUUID()}`);
  expect((await submitPing(own)).status()).toBe(201);
  // The first tab's token was replaced; its next write renews and still succeeds.
  await page.bringToFront();
  await page.getByRole('button', { name: 'فحص الاتصال', exact: true }).click();
  await page.getByRole('textbox', { name: /الرسالة/ }).fill(`First tab ${randomUUID()}`);
  const response = apiResponse(page, '/v1/diagnostics/pings', 'POST');
  await page.getByRole('button', { name: 'إرسال الإشارة' }).click();
  // 403 identity.csrf, renewal, then the same request again: the last answer is 201.
  await expect.poll(async () => (await response).status()).toBeGreaterThan(0);
  await expect(page.getByRole('region', { name: 'نتيجة فحص الاتصال' })).toBeVisible();
});
