import { test, expect } from '@playwright/test';

test('internal navigation preserves the document and shared UI while updating content, metadata and history', async ({ page }) => {
  const documentRequests: string[] = [];
  const errors: string[] = [];
  page.on('request', request => { if (request.isNavigationRequest() && request.resourceType() === 'document') documentRequests.push(request.url()); });
  page.on('pageerror', error => errors.push(error.message));
  await page.goto('./');
  await page.evaluate(() => { (window as any).routeMarker = 'same-document'; (window as any).headerNode = document.querySelector('.site-header'); (window as any).footerNode = document.querySelector('.site-footer'); });
  await page.locator('.desktop-nav [data-docs-link]').click();
  await expect(page).toHaveURL(new RegExp('/docs/$'));
  await page.evaluate(() => { (window as any).sidebarNode = document.querySelector('.docs-sidebar'); });
  await page.locator('.docs-sidebar').getByRole('link', {name:'Google Gemini setup',exact:true}).click();
  await expect(page.getByRole('heading',{level:1})).toHaveText('Set up Google Gemini.');
  await expect(page.locator('.docs-sidebar [aria-current="page"]')).toHaveText('Google Gemini setup');
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', new RegExp('/docs/google-gemini/$'));
  const title = await page.title();
  await page.locator('.docs-sidebar').getByText('Using Bunny', {exact:true}).click();
  await page.locator('.docs-sidebar').getByRole('link',{name:'FAQ & troubleshooting',exact:true}).click();
  await expect(page).toHaveURL(new RegExp('/docs/faq/$'));
  expect(await page.title()).not.toBe(title);
  await expect(page.locator('.docs-sidebar [aria-current="page"]')).toHaveText('FAQ & troubleshooting');
  expect(await page.evaluate(() => (window as any).sidebarNode === document.querySelector('.docs-sidebar'))).toBe(true);
  await page.goBack();
  await expect(page.getByRole('heading',{level:1})).toHaveText('Set up Google Gemini.');
  await page.goForward();
  await expect(page).toHaveURL(new RegExp('/docs/faq/$'));
  await page.locator('.site-header .brand').click();
  await expect(page.locator('h1')).toContainText('Your voice.');
  expect(await page.evaluate(() => ({marker:(window as any).routeMarker,header:(window as any).headerNode===document.querySelector('.site-header'),footer:(window as any).footerNode===document.querySelector('.site-footer')}))).toEqual({marker:'same-document',header:true,footer:true});
  await expect(page.locator('[data-docs-link]')).not.toHaveClass(/active/);
  await page.getByRole('button',{name:'Pause waveform preview'}).click();
  await expect(page.locator('[data-demo-label]')).toHaveText('Bunny is ready');
  expect(documentRequests).toHaveLength(1);
  expect(errors).toEqual([]);
});

test('mobile controls and screenshot viewers reinitialize without duplicate handlers, including blocked storage', async ({ page }) => {
  await page.setViewportSize({width:390,height:844});
  await page.addInitScript(() => { Storage.prototype.getItem=()=>{throw new Error('blocked')}; Storage.prototype.setItem=()=>{throw new Error('blocked')}; });
  await page.goto('./');
  await page.getByRole('button',{name:'Switch to light theme'}).click();
  for (const topic of ['Google Gemini setup','FAQ & troubleshooting','Google Gemini setup']) {
    await page.getByRole('button',{name:'Open navigation menu'}).click();
    await page.getByRole('dialog',{name:'Website navigation'}).getByRole('link',{name:topic,exact:true}).click();
    await expect(page.getByRole('dialog',{name:'Website navigation'})).not.toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('data-theme','light');
    await expect(page.locator('body')).not.toHaveClass(/menu-open|image-viewer-open/);
    expect(await page.locator('.image-viewer').count()).toBeLessThanOrEqual(1);
    if (topic === 'Google Gemini setup') {
      await page.locator('.screenshot-zoom-link').first().click();
      await expect(page.getByRole('dialog',{name:'Screenshot viewer'})).toBeVisible();
      await page.keyboard.press('Escape');
      await expect(page.getByRole('dialog',{name:'Screenshot viewer'})).not.toBeVisible();
    }
  }
  await page.getByRole('button',{name:'Switch to dark theme'}).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme','dark');
});

test('routing works without the native View Transitions API and restores a docs anchor on Back', async ({ page }) => {
  await page.addInitScript(() => { Object.defineProperty(document,'startViewTransition',{value:undefined,configurable:true}); });
  await page.goto('docs/google-gemini/');
  await page.evaluate(() => { (window as any).routeMarker='fallback'; });
  const heading=page.locator('.prose h2[id]').nth(3);
  const id=await heading.getAttribute('id');
  await page.locator('[data-toc-link]').filter({hasText:await heading.innerText()}).click();
  await expect(page).toHaveURL(new RegExp('#'+id+'$'));
  await expect.poll(()=>heading.evaluate(e=>Math.abs(e.getBoundingClientRect().top))).toBeLessThan(180);
  await page.locator('.docs-sidebar').getByRole('link',{name:'OpenAI setup',exact:true}).click();
  await expect(page).toHaveURL(new RegExp('/docs/openai/$'));
  await page.goBack();
  await expect(page).toHaveURL(new RegExp('#'+id+'$'));
  expect(await page.evaluate(()=>(window as any).routeMarker)).toBe('fallback');
});