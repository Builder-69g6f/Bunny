import type { APIRoute } from 'astro';
import { pageUrl } from '../lib/site';
export const prerender = true;
export const GET: APIRoute = ({ site }) => new Response('User-agent: *\nAllow: /\nSitemap: ' + new URL(pageUrl('sitemap.xml').replace(/\/$/, ''), site).href + '\n', { headers: { 'Content-Type': 'text/plain' } });
