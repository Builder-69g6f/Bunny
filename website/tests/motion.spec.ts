import { test, expect } from '@playwright/test';

test('page content stays fully visible and stationary on load and after scrolling', async ({ page }) => {
  await page.goto('./');
  const content = page.locator('.hero h1,.hero-description,.feature-card,.settings-shot,.section-heading');
  for (const element of await content.all()) {
    await expect(element).toHaveCSS('opacity', '1');
    await expect(element).toHaveCSS('transform', 'none');
    expect(await element.evaluate(e => e.getAnimations().length)).toBe(0);
  }
  await page.locator('.settings-shot').last().scrollIntoViewIfNeeded();
  await expect(page.locator('.settings-shot').last()).toHaveCSS('transform', 'none');
  await page.goto('docs/');
  expect(await page.locator('.doc-heading').evaluate(e => e.getAnimations().length)).toBe(0);
});

test('clicking a screenshot zooms into a focused viewer and Escape returns focus and scroll position', async ({ page }) => {
  await page.setViewportSize({width:1440,height:960});
  await page.goto('./');
  const link = page.locator('.settings-shot a').first();
  await link.scrollIntoViewIfNeeded();
  const before = await page.evaluate(() => scrollY);
  await link.click();
  const dialog = page.getByRole('dialog', {name:'Screenshot viewer'});
  await expect(dialog).toBeVisible();
  await expect(dialog.locator('img')).toHaveAttribute('src', /bunny-keyboard.png/);
  await expect(dialog.getByRole('button', {name:'Close screenshot viewer'})).toBeFocused();
  await expect(dialog.getByRole('link', {name:/Open original/})).toHaveAttribute('href', /bunny-keyboard.png/);
  await expect.poll(() => dialog.locator('img').evaluate(e=>e.getAnimations().length)).toBe(0);
  const width = await dialog.locator('img').evaluate(e=>e.getBoundingClientRect().width);
  expect(width).toBeGreaterThan(1040);
  await page.screenshot({path:'test-results/visual/screenshot-viewer-desktop.png'});
  await page.keyboard.press('Escape');
  await expect(dialog).not.toBeVisible();
  await expect(link).toBeFocused();
  expect(Math.abs(await page.evaluate(()=>scrollY)-before)).toBeLessThan(3);
});

test('documentation screenshots enlarge on mobile in both themes and reduced motion applies live', async ({page})=>{
  await page.setViewportSize({width:390,height:844});
  await page.goto('docs/google-gemini/');
  for (const theme of ['dark','light']) {
    await page.evaluate(theme=>{document.documentElement.dataset.theme=theme;},theme);
    const link=page.locator('.screenshot-zoom-link').first();
    await link.click();
    const dialog=page.getByRole('dialog',{name:'Screenshot viewer'});
    await expect(dialog).toBeVisible();
    await page.emulateMedia({reducedMotion:'reduce'});
    await expect.poll(()=>page.evaluate(()=>document.getAnimations().length)).toBe(0);
    const box=await dialog.locator('img').boundingBox();
    expect(box!.x).toBeGreaterThanOrEqual(0);expect(box!.x+box!.width).toBeLessThanOrEqual(390);
    await page.screenshot({path:'test-results/visual/screenshot-viewer-mobile-'+theme+'.png'});
    await dialog.getByRole('button',{name:'Close screenshot viewer'}).click();
    await expect(dialog).not.toBeVisible();
  }
});

test('without JavaScript the full screenshot URL and all reading content remain available', async ({browser,baseURL})=>{
 const context=await browser.newContext({javaScriptEnabled:false,baseURL});
 const page=await context.newPage();await page.goto('./');
 await expect(page.locator('h1')).toHaveCSS('opacity','1');
 await expect(page.locator('.settings-shot a').first()).toHaveAttribute('href',/bunny-keyboard.png/);
 await expect(page.locator('.settings-shot a').first()).toHaveAttribute('target','_blank');
 await page.goto('docs/');await expect(page.locator('.doc-content')).toBeVisible();await context.close();
});
