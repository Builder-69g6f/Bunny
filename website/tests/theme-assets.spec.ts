import { test, expect } from '@playwright/test';
import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

test('every built external website link opens in a safe new tab', async ({page})=>{
  const dist=fileURLToPath(new URL('../dist/',import.meta.url));
  function files(folder:string):string[]{return readdirSync(folder,{withFileTypes:true}).flatMap(e=>e.isDirectory()?files(resolve(folder,e.name)):e.name.endsWith('.html')?[resolve(folder,e.name)]:[]);}
  const failures:string[]=[];
  for(const path of files(dist)){
    const invalid=await page.evaluate(html=>{
      const doc=new DOMParser().parseFromString(html,'text/html');
      return [...doc.querySelectorAll<HTMLAnchorElement>('a[href]')].filter(a=>/^https?:/.test(a.getAttribute('href')??'')&&!a.hasAttribute('download')).filter(a=>a.target!=='_blank'||!a.relList.contains('noopener')||!a.relList.contains('noreferrer')).map(a=>a.getAttribute('href'));
    },readFileSync(path,'utf8'));
    failures.push(...invalid.map(href=>path+' -> '+href));
  }
  expect(failures).toEqual([]);
  await page.route('https://github.com/Builder-69g6f/Bunny',route=>route.fulfill({contentType:'text/html',body:'<title>External link test</title>'}));
  await page.goto('./');const original=page.url();
  const popupPromise=page.waitForEvent('popup');
  await page.locator('.desktop-nav').getByRole('link',{name:'GitHub',exact:true}).click();
  const popup=await popupPromise;
  await popup.waitForLoadState('domcontentloaded');
  expect(page.url()).toBe(original);
  await expect(popup).toHaveURL('https://github.com/Builder-69g6f/Bunny');
  await popup.close();
});

test('screenshots and their enlarged originals follow the explicit site theme across navigation', async({page})=>{
  await page.setViewportSize({width:1440,height:960});
  await page.goto('./');
  const shot=page.locator('.settings-shot').first();
  await page.getByRole('button',{name:'Switch to light theme'}).click();
  await expect(shot.locator('img[data-theme-image="dark"]')).not.toBeVisible();
  await expect(shot.locator('img[data-theme-image="light"]')).toBeVisible();
  await expect(shot.locator('a')).toHaveAttribute('href',/bunny-keyboard-light.png$/);
  await shot.scrollIntoViewIfNeeded();
  await shot.locator('img[data-theme-image="light"]').evaluate(async e=>{await (e as HTMLImageElement).decode();});
  await shot.screenshot({path:'test-results/visual/light-keyboard-screenshot.png'});
  await shot.locator('a').click();
  const viewer=page.getByRole('dialog',{name:'Screenshot viewer'});
  await expect(viewer.locator('img')).toHaveAttribute('src',/bunny-keyboard-light.png$/);
  await expect(viewer.getByRole('link',{name:/Open original/})).toHaveAttribute('href',/bunny-keyboard-light.png$/);
  await page.keyboard.press('Escape');await expect(viewer).not.toBeVisible();
  await page.locator('[data-docs-link]').click();
  await page.locator('.docs-sidebar').getByRole('link',{name:'Google Gemini setup',exact:true}).click();
  const link=page.locator('.screenshot-zoom-link').first();
  await expect(link.locator('img[data-theme-image="light"]')).toBeVisible();
  await expect(link).toHaveAttribute('href',/bunny-api-keys-light.png$/);
  await link.click();
  await expect(viewer.locator('img')).toHaveAttribute('src',/bunny-api-keys-light.png$/);
  await page.keyboard.press('Escape');await expect(viewer).not.toBeVisible();
  await page.evaluate(()=>window.scrollTo({top:0,behavior:'instant'}));
  await page.getByRole('button',{name:'Switch to dark theme'}).click();
  await expect(link.locator('img[data-theme-image="dark"]')).toBeVisible();
  await expect(link.locator('img[data-theme-image="light"]')).not.toBeVisible();
  await expect(link).toHaveAttribute('href',/bunny-api-keys.png$/);
});

test('shorter navbar keeps the existing logo and button sizes', async({page})=>{
 await page.setViewportSize({width:1440,height:960});await page.goto('./');
 await expect(page.locator('.header-inner')).toHaveCSS('min-height','72px');
 await expect(page.locator('.site-header .brand img')).toHaveCSS('width','40px');
 await expect(page.locator('.header-download')).toHaveCSS('min-height','46px');
 await page.setViewportSize({width:390,height:844});
 await expect(page.locator('.header-inner')).toHaveCSS('min-height','64px');
 await expect(page.locator('.site-header .brand img')).toHaveCSS('width','32px');
 await page.screenshot({path:'test-results/visual/compact-navbar-mobile.png'});
});