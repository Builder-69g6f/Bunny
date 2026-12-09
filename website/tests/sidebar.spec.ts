import { test, expect } from '@playwright/test';

test('desktop sidebar collapses only on the current page and reopens on Docs-to-Docs navigation', async ({page})=>{
  await page.setViewportSize({width:1440,height:960});
  await page.goto('docs/google-gemini/');
  const sidebar=page.locator('.docs-sidebar');
  await expect(sidebar).toBeVisible();
  await expect(sidebar.locator('.sidebar-title')).toHaveText('Docs');
  const expanded=await page.locator('.docs-body').evaluate(e=>e.getBoundingClientRect().width);
  await page.getByRole('button',{name:'Hide documentation sidebar'}).click();
  await expect(sidebar).not.toBeVisible();
  const collapsed=await page.locator('.docs-body').evaluate(e=>e.getBoundingClientRect().width);
  expect(collapsed-expanded).toBeGreaterThan(80);
  await page.locator('.desktop-nav').getByRole('link',{name:'FAQ',exact:true}).click();
  await expect(page).toHaveURL(new RegExp('/docs/faq/$'));
  await expect(sidebar).toBeVisible();
  await expect(page.getByRole('button',{name:'Hide documentation sidebar'})).toHaveAttribute('aria-expanded','true');
  await expect(sidebar.locator('[aria-current="page"]')).toHaveText('FAQ & troubleshooting');
  const group=sidebar.locator('details').filter({has:page.getByText('Using Bunny',{exact:true})});
  await group.locator('summary').click();
  await expect(group.getByRole('link',{name:'Privacy & data'})).not.toBeVisible();
  await group.locator('summary').click();
  await expect(group.getByRole('link',{name:'Privacy & data'})).toBeVisible();
  const development=sidebar.locator('details').filter({has:page.getByText('Development',{exact:true})});
  await development.locator('summary').click();
  await expect(development.getByRole('link',{name:'Release notes',exact:true})).toBeVisible();
});

test('mobile docs starts expanded, can collapse locally and reopens on the next page', async ({page})=>{
  await page.setViewportSize({width:390,height:844});
  await page.goto('docs/google-gemini/');
  const sidebar=page.locator('.docs-sidebar');
  await expect(sidebar).toBeVisible();
  await page.getByRole('button',{name:'Hide documentation sidebar'}).click();
  const heading=page.locator('.doc-heading');
  const closedTop=await heading.evaluate(e=>e.getBoundingClientRect().top);
  await page.getByRole('button',{name:'Show documentation sidebar'}).click();
  expect(await heading.evaluate(e=>e.getBoundingClientRect().top)-closedTop).toBeGreaterThan(150);
  await expect(page.getByRole('button',{name:'Hide documentation sidebar'})).toBeInViewport();
  await page.screenshot({path:'test-results/visual/docs-default-expanded-mobile.png'});
  await page.keyboard.press('Escape');
  await expect(sidebar).not.toBeVisible();
  await expect(page.getByRole('button',{name:'Show documentation sidebar'})).toBeFocused();
  await page.getByRole('button',{name:'Open navigation menu'}).click();
  await page.getByRole('dialog',{name:'Website navigation'}).getByRole('link',{name:'OpenAI setup',exact:true}).click();
  await expect(page).toHaveURL(new RegExp('/docs/openai/$'));
  await expect(sidebar).toBeVisible();
});

test('landing header remains sticky and docs header scrolls normally after soft navigation', async ({page})=>{
  await page.setViewportSize({width:1440,height:960});
  await page.goto('./');
  await page.evaluate(()=>window.scrollTo({top:document.body.scrollHeight,behavior:'instant'}));
  expect(await page.locator('.site-header').evaluate(e=>Math.abs(e.getBoundingClientRect().top))).toBeLessThan(2);
  await page.locator('[data-docs-link]').click();
  await page.locator('.docs-sidebar').getByRole('link',{name:'Google Gemini setup',exact:true}).click();
  await expect(page).toHaveURL(/docs\/google-gemini\/$/);
  await expect(page.locator('html')).toHaveAttribute('data-layout','docs');
  // The router restores scroll after swapping; wait for that lifecycle before measuring.
  await expect.poll(async()=>{
    await page.evaluate(()=>window.scrollTo({top:700,behavior:'instant'}));
    return page.locator('.site-header').evaluate(e=>e.getBoundingClientRect().bottom);
  }).toBeLessThan(0);
  expect(await page.locator('.docs-toolbar').evaluate(e=>Math.abs(e.getBoundingClientRect().top))).toBeLessThan(2);
  await page.getByRole('navigation',{name:'Breadcrumb'}).getByRole('link',{name:'Home',exact:true}).click();
  await expect(page.locator('.site-header')).toHaveCSS('position','sticky');
});

test('landing entry and Back/Forward always reset a previously collapsed Docs sidebar', async ({page})=>{
  await page.setViewportSize({width:1440,height:960});
  await page.goto('./');
  await page.getByRole('link',{name:'Set up your API key',exact:true}).click();
  await expect(page.locator('.docs-sidebar')).toBeVisible();
  await page.getByRole('button',{name:'Hide documentation sidebar'}).click();
  await page.locator('.desktop-nav').getByRole('link',{name:'FAQ',exact:true}).click();
  await expect(page.locator('.docs-sidebar')).toBeVisible();
  await page.getByRole('button',{name:'Hide documentation sidebar'}).click();
  await page.goBack();
  await expect(page).toHaveURL(new RegExp('/docs/get-started/$'));
  await expect(page.locator('.docs-sidebar')).toBeVisible();
  await page.getByRole('button',{name:'Hide documentation sidebar'}).click();
  await page.goForward();
  await expect(page).toHaveURL(new RegExp('/docs/faq/$'));
  await expect(page.locator('.docs-sidebar')).toBeVisible();
  await page.getByRole('button',{name:'Hide documentation sidebar'}).click();
  await page.getByRole('navigation',{name:'Breadcrumb'}).getByRole('link',{name:'Home',exact:true}).click();
  await page.locator('[data-docs-link]').click();
  await expect(page.locator('.docs-sidebar')).toBeVisible();
});