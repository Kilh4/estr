// Drives the ESTR Android app on a running emulator or phone through Playwright's Android support (P0-5 slice b):
// open the app, sign in as a device, open «فحص الاتصال», send a ping, read the ping id and the audit sequence from the screen,
// and save a screenshot of the phone. Run by deploy/e2e-android.sh, which starts the stack, the emulator and installs the APK.
// Reads ESTR_E2E_USER and ESTR_E2E_PASSWORD from its environment and never prints the password.
import { _android as android } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
import { randomUUID } from 'node:crypto';

const { ESTR_E2E_USER: username, ESTR_E2E_PASSWORD: password, ESTR_E2E_OUT: out = '../artifacts' } = process.env;
if (!username || !password) throw new Error('ESTR_E2E_USER and ESTR_E2E_PASSWORD are required.');

const [device] = await android.devices();
if (!device) throw new Error('No Android device or emulator is connected (adb devices).');
console.log(`device: ${device.model()} serial ${device.serial()}`);
try {
  await device.shell('am force-stop com.estr.erp');
  await device.shell('am start -n com.estr.erp/.MainActivity');
  const webView = await device.webView({ pkg: 'com.estr.erp' }, { timeout: 60000 });
  const page = await webView.page();
  console.log(`webview: ${await page.evaluate(() => navigator.userAgent.match(/Chrome\/[\d.]+/)?.[0] ?? 'unknown')}`);

  const submit = page.getByRole('button', { name: 'دخول', exact: true });
  await submit.waitFor({ timeout: 60000 });
  // Fill and clear the credentials in one turn inside the WebView, so no trace or screenshot can hold them.
  await submit.evaluate((button, c) => {
    const form = button.form;
    const user = form.elements.namedItem('username');
    const pass = form.elements.namedItem('password');
    try { user.value = c.username; pass.value = c.password; form.requestSubmit(button); }
    finally { user.value = ''; pass.value = ''; }
  }, { username, password });
  await page.getByRole('button', { name: 'خروج' }).waitFor({ timeout: 30000 });
  console.log('sign-in: ok (device session)');

  await page.getByRole('button', { name: 'فحص الاتصال', exact: true }).click();
  const message = `Android ping ${randomUUID()}`;
  await page.getByRole('textbox', { name: /الرسالة/ }).fill(message);
  await page.getByRole('button', { name: 'إرسال الإشارة' }).click();
  const result = page.getByRole('region', { name: 'نتيجة فحص الاتصال' });
  await result.waitFor({ timeout: 30000 });
  const text = await result.innerText();
  const id = text.match(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i)?.[0];
  const seq = text.match(/الرقم التسلسلي للتدقيق\s*(\d+)/)?.[1];
  if (!id || !seq) throw new Error('The ping result did not show an id and an audit sequence.');
  console.log(`ping: id ${id} audit seq ${seq}`);

  mkdirSync(out, { recursive: true });
  writeFileSync(`${out}/mobile-ping.png`, await device.screenshot());
  console.log(`screenshot: ${out}/mobile-ping.png`);
  writeFileSync(`${out}/mobile-ping.json`, JSON.stringify({ id, seq: Number(seq), model: device.model() }) + '\n');
} finally {
  await device.close();
}
