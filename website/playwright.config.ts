import { defineConfig } from '@playwright/test';
const port = process.env.WEBSITE_TEST_PORT ?? '4322';
const base = (process.env.WEBSITE_BASE_PATH ?? '/Bunny').replace(/\/+$/, '');
export default defineConfig({
  testDir: './tests',
  fullyParallel: false,
  workers: 1,
  timeout: 45000,
  expect: { timeout: 7000 },
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: 'http://127.0.0.1:' + port + base + '/',
    browserName: 'chromium',
    channel: 'chrome',
    headless: true,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  webServer: {
    command: 'npm run preview -- --port ' + port,
    url: 'http://127.0.0.1:' + port + base + '/',
    reuseExistingServer: false,
    timeout: 30000,
    env: { ASTRO_TELEMETRY_DISABLED: '1' },
  },
});
