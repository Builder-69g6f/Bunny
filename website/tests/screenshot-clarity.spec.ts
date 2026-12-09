import {test,expect} from '@playwright/test';
import {readFile} from 'node:fs/promises';
import sharp from 'sharp';

test.use({channel:'msedge'});

test('Edge uses native text captures without a second resize at common Windows scales', async({browser,baseURL})=>{
 for(const density of [1,1.25,1.5,1.75,2]){
  const context=await browser.newContext({baseURL,viewport:{width:1366,height:960},deviceScaleFactor:density});
  try{
   const page=await context.newPage();await page.goto('./');
   for(const theme of ['dark','light']){
    if(await page.locator('html').getAttribute('data-theme')!==theme)await page.getByRole('button',{name:'Switch to '+theme+' theme'}).click();
    const img=page.locator('.start-section img[data-theme-image="'+theme+'"]');
    await img.scrollIntoViewIfNeeded();await img.evaluate(async e=>(e as HTMLImageElement).decode());
    const details=await img.evaluate(e=>({src:(e as HTMLImageElement).currentSrc,width:e.getBoundingClientRect().width,height:e.getBoundingClientRect().height,border:getComputedStyle(e).borderWidth}));
    expect(details.width).toBe(1040);expect(details.height).toBe(720);expect(details.border).toBe('0px');
    expect(details.src).toMatch(new RegExp('-'+Math.round(1040*density)+'[.]webp$'));
   }
  }finally{await context.close();}
 }
});

test('native WebP variants retain the captured text pixels',async()=>{
 for(const name of ['keyboard','api-keys','dictation-toolkit'])for(const theme of ['','-light'])for(const width of [1040,1300,1560,1820]){
  const stem='bunny-'+name+theme+'-'+width;
  const source=await sharp(await readFile('assets/screenshots/'+stem+'.png')).removeAlpha().raw().toBuffer();
  const output=await sharp(await readFile('public/images/'+stem+'.webp')).removeAlpha().raw().toBuffer();
  expect(output.equals(source),stem).toBe(true);
 }
});