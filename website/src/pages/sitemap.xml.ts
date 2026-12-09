import type { APIRoute } from 'astro';
import { getDocuments } from '../lib/documents';
import { pageUrl, docUrl } from '../lib/site';
export const prerender = true;
export const GET: APIRoute = ({ site }) => {
  const paths = [pageUrl(), docUrl(), docUrl('download'), docUrl('dictation-toolkit'), docUrl('releases'), ...getDocuments().map(d => docUrl(d.slug))];
  const xml = '<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">' + [...new Set(paths)].map(path => '<url><loc>' + new URL(path, site).href + '</loc></url>').join('') + '</urlset>';
  return new Response(xml, { headers: { 'Content-Type': 'application/xml' } });
};
