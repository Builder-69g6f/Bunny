import { test, expect } from '@playwright/test';
import { readdirSync, readFileSync } from 'node:fs';
import { resolve, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
const release = JSON.parse(readFileSync(new URL('../src/data/release.json', import.meta.url), 'utf8')) as { version: string; installerUrl: string };
const origin = 'http://127.0.0.1:' + (process.env.WEBSITE_TEST_PORT ?? '4322');
const base = (process.env.WEBSITE_BASE_PATH ?? '/Bunny').replace(/\/+$/, '');
const home = base + '/';
const docs = home + 'docs/';
const dist = fileURLToPath(new URL('../dist/', import.meta.url));
function htmlFiles(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap(entry => entry.isDirectory() ? htmlFiles(resolve(directory, entry.name)) : entry.name === 'index.html' ? [resolve(directory, entry.name)] : []);
}

test('every generated page, asset link and documentation anchor resolves', async ({ request, page }) => {
  test.setTimeout(180000);
  const targets = new Map<string, { ids: string[]; links: string[]; images: string[] }>();
  const failures: string[] = [];
  for (const file of htmlFiles(dist)) {
    const suffix = relative(dist, file).replace(/\\/g, '/').replace(/index\.html$/, '');
    const path = home + suffix;
    const response = await request.get(origin + path);
    expect(response.status(), path).toBe(200);
    const html = await response.text();
    const data = await page.evaluate(html => {
      const document = new DOMParser().parseFromString(html, 'text/html');
      return { ids: [...document.querySelectorAll('[id]')].map(e => e.id), links: [...document.querySelectorAll<HTMLAnchorElement>('a[href]')].map(a => a.getAttribute('href')!), images: [...document.querySelectorAll<HTMLImageElement>('img[src]')].map(a => a.getAttribute('src')!), h1: document.querySelectorAll('h1').length, title: document.title, description: document.querySelector('meta[name="description"]')?.getAttribute('content') };
    }, html);
    expect(data.h1, path + ' main heading').toBe(1);
    expect(data.title).toContain('Bunny');
    expect(data.description).toBeTruthy();
    targets.set(path, data);
  }
  const checkedAssets = new Set<string>();
  for (const [source, data] of targets) {
    for (const link of data.links) {
      const target = new URL(link, origin + source);
      if (target.origin !== origin) continue;
      const route = targets.get(target.pathname);
      if (!route && /\.(png|jpe?g|webp|svg)$/i.test(target.pathname)) { const response = await request.get(target.href); if (!response.ok()) failures.push(source + ' -> missing linked image ' + target.pathname); continue; }
      if (!route) failures.push(source + ' -> missing route ' + target.pathname);
      else if (target.hash && target.hash !== '#' && !route.ids.includes(decodeURIComponent(target.hash.slice(1)))) failures.push(source + ' -> missing anchor ' + target.pathname + target.hash);
    }
    for (const image of data.images) {
      const target = new URL(image, origin + source);
      if (target.origin !== origin || checkedAssets.has(target.href)) continue;
      checkedAssets.add(target.href);
      const response = await request.get(target.href);
      if (!response.ok()) failures.push(source + ' -> missing image ' + target.pathname);
    }
  }
  expect(failures).toEqual([]);
  expect(targets.size).toBeGreaterThanOrEqual(20);
  for (const removed of ['readme', 'screenshot-capture', 'third-party-notices', 'license']) expect(targets.has(docs + removed + '/')).toBe(false);
});

test('dark is the default even when the operating system prefers light', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto(home);
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await expect(page.locator('body')).toHaveCSS('background-color', 'rgb(16, 20, 20)');
});

test('the theme persists through navigation and refresh without a startup flash', async ({ page }) => {
  await page.goto(home);
  await page.getByRole('button', { name: 'Switch to light theme' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
  await page.locator('.desktop-nav').getByRole('link', { name: 'Docs', exact: true }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
  await page.reload();
  await expect(page.locator('body')).toHaveCSS('background-color', 'rgb(245, 247, 246)');
  await page.getByRole('button', { name: 'Switch to dark theme' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
});

test('theme switching works when browser storage is unavailable', async ({ page }) => {
  await page.addInitScript(() => {
    Storage.prototype.getItem = () => { throw new Error('Storage blocked for test'); };
    Storage.prototype.setItem = () => { throw new Error('Storage blocked for test'); };
  });
  await page.goto(home);
  await page.getByRole('button', { name: 'Switch to light theme' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
});

test('mobile menu opens, closes with Escape, restores focus and navigates', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(home);
  const trigger = page.getByRole('button', { name: 'Open navigation menu' });
  await trigger.click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).not.toBeVisible();
  await expect(trigger).toBeFocused();
  await trigger.click();
  await page.getByRole('dialog').getByRole('link', { name: 'Google Gemini setup', exact: true }).click();
  await expect(page).toHaveURL(docs + 'google-gemini/');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Set up Google Gemini.');
});

test('the download button starts a file download with one click', async ({ page }) => {
  await page.goto(home);
  const links = page.locator('[data-installer-download]');
  for (const link of await links.all()) expect(await link.getAttribute('href')).toBe(release.installerUrl);
  await page.route(release.installerUrl, route => route.fulfill({ status: 200, contentType: 'application/octet-stream', headers: { 'Content-Disposition': 'attachment; filename="Bunny-Setup-' + release.version + '-win-x64.exe"' }, body: 'Browser test fixture, not an installer.' }));
  const event = page.waitForEvent('download');
  await page.getByRole('link', { name: 'Download for Windows', exact: true }).click();
  const download = await event;
  expect(download.suggestedFilename()).toBe('Bunny-Setup-' + release.version + '-win-x64.exe');
  expect(page.url()).toBe(origin + home);
  await download.cancel();
});

test('the waveform preview pauses and resumes without microphone access', async ({ page }) => {
  await page.goto(home);
  await page.getByRole('button', { name: 'Pause waveform preview' }).click();
  await expect(page.locator('[data-demo-label]')).toHaveText('Bunny is ready');
  await expect(page.locator('[data-waveform]')).toHaveClass(/paused/);
  await page.getByRole('button', { name: 'Play waveform preview' }).click();
  await expect(page.locator('[data-demo-label]')).toHaveText('Listening');
});

test('key desktop and mobile pages fit both themes and load without browser errors', async ({ page }) => {
  test.setTimeout(180000);
  const errors: string[] = [];
  page.on('pageerror', error => errors.push(error.message));
  const routes = [home, docs, docs + 'get-started/', docs + 'google-gemini/', docs + 'openai/', docs + 'dictation-toolkit/', docs + 'faq/', docs + 'privacy/', docs + 'provider-terms/', docs + 'download/', docs + 'contributing/', docs + 'releases/'];
  for (const width of [320, 390, 768, 1440]) {
    await page.setViewportSize({ width, height: 960 });
    for (const theme of ['dark', 'light']) {
      await page.addInitScript(theme => localStorage.setItem('bunny-theme', theme), theme);
      for (const route of routes) {
        await page.goto(route);
        await page.evaluate(() => document.fonts.ready);
        const dimensions = await page.evaluate(() => ({ full: document.documentElement.scrollWidth, viewport: document.documentElement.clientWidth }));
        expect(dimensions.full, route + ' ' + width + ' ' + theme).toBeLessThanOrEqual(dimensions.viewport + 1);
        const broken = await page.locator('img').evaluateAll(async elements => { const images = elements.filter((image): image is HTMLImageElement => image instanceof HTMLImageElement); await Promise.all(images.map(async image => { image.loading = 'eager'; try { await image.decode(); } catch { /* Report failed images below. */ } })); return images.filter(image => image.naturalWidth === 0).map(image => image.src); });
        expect(broken, route).toEqual([]);
      }
      if (width === 390 || width === 1440) {
        await page.goto(home);
        await page.evaluate(async () => { await document.fonts.ready; await Promise.all([...document.images].map(async image => { image.loading = 'eager'; await image.decode(); })); });
        await page.screenshot({ path: 'test-results/visual/home-' + width + '-' + theme + '.png', fullPage: true, animations: 'disabled' });
        await page.goto(docs + 'google-gemini/');
        await page.evaluate(async () => { await document.fonts.ready; await Promise.all([...document.images].map(async image => { image.loading = 'eager'; await image.decode(); })); });
        await page.screenshot({ path: 'test-results/visual/guide-' + width + '-' + theme + '.png', fullPage: true, animations: 'disabled' });
      }
    }
  }
  expect(errors).toEqual([]);
});

test('unknown routes show the branded recovery page', async ({ page }) => {
  const response = await page.goto(home + 'this-page-does-not-exist/');
  expect(response?.status()).toBe(404);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Let’s get you back to your flow.');
});
