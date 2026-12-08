import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';

const screen = JSON.parse(readFileSync(new URL('../../contracts/screens/workflow.decision.screen.json', import.meta.url)));
const request = {
  id: 'd0f3db15-417d-418c-92a5-a7b76ce27fe0', documentRef: 'REQ-001', documentTypeName: 'طلب اعتماد',
  amount: '100.00', currency: 'SAR', currencyName: 'ريال', requestedAt: '2026-01-01T10:00:00Z', statusName: 'بانتظار الاعتماد', pendingStep: 2, pendingStepName: 'مراجعة مدير المشروع'
};
const detail = { request, youCanDecide: true, approvedAmount: null, steps: [], notes: [] };

test('(mocked API) approver opens the inbox, changes decision, gets a new key for a changed body, retries the same command and signs out', async ({ page }) => {
  const calls = [];
  let submitted = false;
  let logoutToken;
  let logoutMethod;
  let signedIn = false; // like the real server: /me is 401 until sign-in sets the cookie (SEC-1 renews the CSRF token for a live cookie)
  await page.route('**/v1/**', async route => {
    const path = new URL(route.request().url()).pathname;
    let response;
    if (path === '/v1/identity/sessions') {
      expect(route.request().postDataJSON().client).toBe('browser');
      signedIn = true;
      response = { csrfToken: 'test-csrf', sessionId: 'test-session', user: { displayName: 'مراجع الاختبار' } };
    } else if (path === '/v1/identity/me') {
      if (!signedIn) return route.fulfill({ status: 401, contentType: 'application/problem+json', json: { status: 401, code: 'session.unknown', title: 'unknown session' } });
      response = { sessionId: 'test-session', displayName: 'مراجع الاختبار' };
    } else if (path === '/v1/identity/sessions/current') {
      logoutToken = route.request().headers()['x-csrf-token'];
      logoutMethod = route.request().method();
      return route.fulfill({ status: 204 });
    } else if (path === '/v1/workflow/inbox') {
      response = { requests: submitted ? [] : [request] };
    } else if (path === '/v1/screens/workflow.decision') {
      response = screen;
    } else if (path.endsWith('/decisions')) {
      calls.push({ body: route.request().postDataJSON(), headers: route.request().headers() });
      if (calls.length <= 2) return route.abort();   // the first two attempts never reach the server
      submitted = true;
      response = { ...detail, youCanDecide: false, approvedAmount: '25.00', request: { ...request, statusName: 'معتمد جزئيًا' } };
    } else if (path === '/v1/workflow/requests/' + request.id) {
      response = detail;
    } else {
      throw new Error('Unexpected API route: ' + path);
    }
    await route.fulfill({ json: response });
  });
  await page.goto('/');
  await page.getByLabel('اسم المستخدم').fill('reviewer');
  await page.getByLabel('كلمة المرور').fill('fixture-only');
  await page.getByRole('button', { name: 'دخول', exact: true }).click();
  await expect(page.getByText('مراجع الاختبار')).toBeVisible();
  await page.reload();
  await page.getByRole('button', { name: /REQ-001/ }).click();
  const choice = page.getByRole('combobox');
  const amount = page.getByRole('textbox', { name: /المبلغ المعتمد/ });
  const comment = page.getByRole('textbox', { name: /ملاحظة القرار/ });
  await expect(amount).toHaveCount(0);
  await choice.selectOption('approve_partial');
  await amount.fill('25.00');
  await expect(comment).toHaveAttribute('required', '');
  await choice.selectOption('return');
  await expect(amount).toHaveCount(0);
  await choice.selectOption('approve_partial');
  await comment.fill('اعتماد جزء من الطلب');
  await page.getByRole('button', { name: 'إرسال القرار' }).click();
  await expect.poll(() => calls.length).toBe(1);
  await expect(page.getByRole('alert')).toBeVisible();
  await comment.fill('اعتماد جزء من الطلب بعد المراجعة');   // a changed body is a new command: it must get a new key
  await page.getByRole('button', { name: 'إرسال القرار' }).click();
  await expect.poll(() => calls.length).toBe(2);
  await expect(page.getByRole('alert')).toBeVisible();
  await page.getByRole('button', { name: 'إرسال القرار' }).click();   // the same body again: the same command, the same key
  await expect(page.getByText('سُجّل قرارك.')).toBeVisible();
  expect(calls).toHaveLength(3);
  expect(calls[0].headers['idempotency-key']).toBeTruthy();
  expect(calls[1].headers['idempotency-key']).toBeTruthy();
  expect(calls[1].headers['idempotency-key']).not.toBe(calls[0].headers['idempotency-key']);
  expect(calls[2].headers['idempotency-key']).toBe(calls[1].headers['idempotency-key']);
  expect(calls[2].headers['x-csrf-token']).toBe('test-csrf');
  expect(calls[0].body).toEqual({ decision: 'approve_partial', comment: 'اعتماد جزء من الطلب', approvedAmount: '25.00', step: 2 });
  expect(calls[2].body).toEqual({ decision: 'approve_partial', comment: 'اعتماد جزء من الطلب بعد المراجعة', approvedAmount: '25.00', step: 2 });
  await page.getByRole('button', { name: 'خروج' }).click();
  await expect(page.getByRole('heading', { name: 'تسجيل الدخول' })).toBeVisible();
  expect(logoutMethod).toBe('DELETE');
  expect(logoutToken).toBe('test-csrf');
});
