import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: '.',
  testMatch: '**/*.browser.mjs',
  outputDir: '../../artifacts/web-browser',
  use: { baseURL: 'http://127.0.0.1:4416', channel: process.env.ESTR_TEST_CHROME_CHANNEL || 'chrome' },
  webServer: {
    command: 'npm start -- --port 4416',
    cwd: new URL('..', import.meta.url).pathname.replace(/^\/(?=[A-Za-z]:)/, ''),
    url: 'http://127.0.0.1:4416',
    timeout: 90000
  }
});
