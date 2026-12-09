import {test,expect} from '@playwright/test';
import {readdirSync,readFileSync} from 'node:fs';
import {resolve} from 'node:path';
import {fileURLToPath} from 'node:url';

test('every generated lazy image declares positive intrinsic dimensions',async({page})=>{
 const root=fileURLToPath(new URL('../dist/',import.meta.url));
 function pages(dir:string):string[]{return readdirSync(dir,{withFileTypes:true}).flatMap(e=>e.isDirectory()?pages(resolve(dir,e.name)):e.name.endsWith('.html')?[resolve(dir,e.name)]:[]);}
 const failures:string[]=[];
 for(const file of pages(root)){
  const invalid=await page.evaluate(html=>[...new DOMParser().parseFromString(html,'text/html').querySelectorAll<HTMLImageElement>('img[loading="lazy"]')].filter(img=>!(Number(img.getAttribute('width'))>0&&Number(img.getAttribute('height'))>0)).map(img=>img.getAttribute('src')),readFileSync(file,'utf8'));
  failures.push(...invalid.map(src=>file+' -> '+src));
 }
 expect(failures).toEqual([]);
});

test('documentation screenshots reserve the same height before and after delayed image loading',async({page})=>{
 let release!:()=>void;const gate=new Promise<void>(resolve=>{release=resolve;});
 await page.route('**/images/**',async route=>{await gate;await route.continue();});
 try{
  await page.goto('docs/google-gemini/',{waitUntil:'domcontentloaded'});
  const image=page.locator('.prose img[data-theme-image="dark"]').first();
  await image.scrollIntoViewIfNeeded();
  const before=await image.boundingBox();
  expect(before!.height).toBeGreaterThan(100);
  release();
  await image.evaluate(async e=>{await (e as HTMLImageElement).decode();});
  const after=await image.boundingBox();
  expect(Math.abs(after!.height-before!.height)).toBeLessThanOrEqual(1);
  const src=await image.evaluate(e=>(e as HTMLImageElement).currentSrc);
  expect(src).toMatch(/[.]webp$/);
 }finally{release();}
});
test('screenshots supply enough real pixels for desktop and mobile high-density screens', async ({browser,baseURL}) => {
 for (const [width, density] of [[1440, 1], [1440, 2], [390, 3]]) {
  const context = await browser.newContext({baseURL,viewport:{width,height:960},deviceScaleFactor:density});
  try {
   const page = await context.newPage();
   for (const route of ['./', 'docs/google-gemini/']) {
    await page.goto(route);
    for (const theme of ['dark', 'light']) {
     if (await page.locator('html').getAttribute('data-theme') !== theme) await page.getByRole('button',{name:'Switch to '+theme+' theme'}).click();
     const image = page.locator('img[data-theme-image="'+theme+'"]:visible').first();
     await image.scrollIntoViewIfNeeded();
     await expect.poll(async () => image.evaluate(async node => {
      const img = node as HTMLImageElement;
      try { await img.decode(); } catch { return false; }
      const pixels = Number(img.currentSrc.match(/-(\d+)[.]webp$/)?.[1]);
      return pixels >= Math.min(2080, Math.ceil(img.getBoundingClientRect().width * devicePixelRatio));
     })).toBe(true);
    }
   }
  } finally { await context.close(); }
 }
});
