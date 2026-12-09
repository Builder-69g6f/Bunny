import { test, expect } from '@playwright/test';
import { readFileSync, readdirSync } from 'node:fs';
import { resolve, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const origin = 'http://127.0.0.1:' + (process.env.WEBSITE_TEST_PORT ?? '4322');
const base = (process.env.WEBSITE_BASE_PATH ?? '/Bunny').replace(/\/+$/, '');
const home = base + '/';
const production = process.env.SITE_URL ?? 'https://builder-69g6f.github.io';
const dist = fileURLToPath(new URL('../dist/', import.meta.url));
const release = JSON.parse(readFileSync(new URL('../src/data/release.json', import.meta.url), 'utf8')) as { version: string; installerUrl: string };
function pages(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap(entry => entry.isDirectory() ? pages(resolve(directory, entry.name)) : entry.name === 'index.html' ? [resolve(directory, entry.name)] : []);
}

test('every public page has unique search metadata, canonical URLs and valid structured data', async ({ page, request }) => {
  test.setTimeout(120000);
  const titles = new Set<string>();
  const descriptions = new Set<string>();
  const canonicals = new Set<string>();
  for (const file of pages(dist)) {
    const path = home + relative(dist, file).replace(/\\/g, '/').replace(/index\.html$/, '');
    const response = await request.get(origin + path);
    expect(response.status()).toBe(200);
    const html = await response.text();
    const data = await page.evaluate(html => {
      const doc = new DOMParser().parseFromString(html, 'text/html');
      const meta = (name: string) => doc.querySelector<HTMLMetaElement>('meta[name="' + name + '"]')?.content;
      const og = (name: string) => doc.querySelector<HTMLMetaElement>('meta[property="' + name + '"]')?.content;
      return {
        title: doc.title, description: meta('description'), robots: meta('robots'),
        canonical: doc.querySelector<HTMLLinkElement>('link[rel="canonical"]')?.href,
        ogTitle: og('og:title'), ogDescription: og('og:description'), ogUrl: og('og:url'),
        twitterTitle: meta('twitter:title'), twitterDescription: meta('twitter:description'),
        language: doc.documentElement.lang,
        schemas: [...doc.querySelectorAll('script[type="application/ld+json"]')].map(script => JSON.parse(script.textContent ?? '{}')),
        breadcrumbs: [...doc.querySelectorAll('[aria-label="Breadcrumb"] a, [aria-label="Breadcrumb"] [aria-current="page"]')].map(element => element.textContent?.trim()),
        obsoleteNavigation: [...doc.querySelectorAll('.doc-content p, .doc-content a')].map(element => element.textContent?.trim() ?? '').filter(text => /^(?:User guide|Back to README\.md)$/.test(text) || /\|\s*User guide\s*(?:\||$)/.test(text)),
        links: [...doc.querySelectorAll<HTMLAnchorElement>('a[href]')].map(link => link.getAttribute('href') ?? ''),
      };
    }, html);
    expect(data.title, path).toContain('Bunny');
    expect(data.title.length).toBeLessThanOrEqual(80);
    expect(data.description?.length, path).toBeGreaterThan(70);
    expect(titles.has(data.title), 'Duplicate title: ' + path).toBe(false);
    expect(descriptions.has(data.description!), 'Duplicate description: ' + path).toBe(false);
    titles.add(data.title); descriptions.add(data.description!);
    const canonical = new URL(path, production).href;
    expect(data.canonical, path).toBe(canonical);
    expect(data.ogUrl).toBe(canonical);
    expect(data.ogTitle).toBe(data.title);
    expect(data.twitterTitle).toBe(data.title);
    expect(data.ogDescription).toBe(data.description);
    expect(data.twitterDescription).toBe(data.description);
    expect(data.language).toBe('en');
    expect(data.robots).toContain('index, follow');
    expect(data.robots).not.toContain('noindex');
    expect(data.schemas).toHaveLength(1);
    const graph = data.schemas[0];
    expect(graph['@context']).toBe('https://schema.org');
    expect(Array.isArray(graph['@graph'])).toBe(true);
    const webpage = graph['@graph'].find((node: Record<string, unknown>) => node['@type'] === 'WebPage');
    expect(webpage.url).toBe(canonical);
    expect(webpage.name).toBe(data.title);
    expect(webpage.description).toBe(data.description);
    const breadcrumb = graph['@graph'].find((node: Record<string, unknown>) => node['@type'] === 'BreadcrumbList');
    if (path.startsWith(home + 'docs/')) {
      expect(breadcrumb.itemListElement.map((item: { name: string }) => item.name)).toEqual(data.breadcrumbs);
      expect(breadcrumb.itemListElement.at(-1).item).toBe(canonical);
    } else expect(breadcrumb).toBeUndefined();
    const application = graph['@graph'].find((node: Record<string, unknown>) => node['@type'] === 'SoftwareApplication');
    if (path === home || path === home + 'docs/download/') {
      expect(application.name).toBe('Bunny');
      expect(application.applicationCategory).toBe('ProductivityApplication');
      expect(application.operatingSystem).toContain('Windows');
      expect(application.softwareVersion).toBe(release.version);
      expect(application.downloadUrl).toBe(release.installerUrl);
      expect(application.offers.price).toBe(0);
      expect(application.offers.description).toContain('separate');
      expect(application.aggregateRating).toBeUndefined();
      expect(application.review).toBeUndefined();
    } else expect(application).toBeUndefined();
    expect(data.obsoleteNavigation, path + ' contains obsolete navigation').toEqual([]);
    expect(data.links.some(link => /\/docs\/(?:readme|screenshot-capture|third-party-notices|license)\//.test(link))).toBe(false);
    expect(data.links.some(link => /\/blob\/main\/(?:README\.md|LICENSE|docs\/(?:SCREENSHOT-CAPTURE\.md|THIRD-PARTY-NOTICES\.txt))(?:[?#]|$)/.test(link))).toBe(false);
    canonicals.add(canonical);
  }
  const sitemap = await request.get(origin + home + 'sitemap.xml');
  expect(sitemap.status()).toBe(200);
  const urls = [...(await sitemap.text()).matchAll(/<loc>([^<]+)<\/loc>/g)].map(match => match[1]);
  expect(new Set(urls)).toEqual(canonicals);
  expect(urls.some(url => /localhost|127\.0\.0\.1|404\.html/.test(url))).toBe(false);
});

test('removed docs and unknown pages remain non-indexable errors', async ({ page }) => {
  for (const slug of ['readme', 'screenshot-capture', 'third-party-notices', 'license', 'not-a-real-page']) {
    const response = await page.goto(home + 'docs/' + slug + '/');
    expect(response?.status()).toBe(404);
    await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', /noindex/);
    await expect(page.locator('script[type="application/ld+json"]')).toHaveCount(0);
  }
});
