import { imageDimensions, responsiveScreenshotSources, themedScreenshotMarkup } from './screenshots';
import { readFileSync, readdirSync } from 'node:fs';
import { resolve, relative, dirname } from 'node:path';
import { Marked, Renderer } from 'marked';
import GithubSlugger from 'github-slugger';
import { assetUrl, docUrl, REPOSITORY, release } from './site';

const repository = resolve(process.cwd(), '..');
export interface DocumentDefinition {
  slug: string; title: string; description: string; source: string; section?: string;
}
export interface Heading { id: string; text: string; depth: number; }
export interface RenderedDocument extends DocumentDefinition { html: string; headings: Heading[]; }
const definitions: DocumentDefinition[] = [
  { slug: 'get-started', title: 'Your first dictation starts here.', description: 'A few small steps. No programming required.', source: 'README.md', section: 'Get started' },
  { slug: 'google-gemini', title: 'Set up Google Gemini.', description: 'A click-by-click guide. Keep this page open as you go.', source: 'docs/GOOGLE-GEMINI-SETUP.md' },
  { slug: 'openai', title: 'Set up OpenAI.', description: 'Create a dedicated key, check API billing, and connect Bunny.', source: 'docs/OPENAI-SETUP.md' },
  { slug: 'faq', title: 'A few answers, just in case.', description: 'Small fixes for the moments when your flow gets interrupted.', source: 'docs/FAQ.md' },
  { slug: 'privacy', title: 'Your words deserve clarity.', description: 'What Bunny sends, what it saves, and what you control.', source: 'docs/PRIVACY.md' },
  { slug: 'provider-terms', title: 'Choose with the details in view.', description: 'Provider access, cost and data rules are separate from Bunny.', source: 'docs/PROVIDER-TERMS.md' },
  { slug: 'contributing', title: 'A small app. A shared project.', description: 'Build Bunny, improve a detail, or help someone get started.', source: 'docs/DEVELOPMENT.md' },
  { slug: 'architecture', title: 'How the pieces fit together.', description: 'A reference for contributors working on behavior and Windows integration.', source: 'docs/ARCHITECTURE.md' },
  { slug: 'signing', title: 'Know what you’re installing.', description: 'Release integrity, signing, and the project’s reference documents.', source: 'docs/SIGNING.md' },
];
const versions = readdirSync(resolve(repository, 'docs/changes')).filter(f => /^\d+\.\d+\.\d+\.md$/.test(f)).sort((a, b) => b.localeCompare(a, undefined, { numeric: true }));
for (const file of versions) {
  const version = file.replace(/\.md$/, '');
  definitions.push({ slug: 'releases/' + version, title: 'Bunny ' + version, description: 'Detailed changes, checks, and compatibility notes for this version.', source: 'docs/changes/' + file });
}
const sourceRoutes = new Map(definitions.filter(d => !d.section).map(d => [d.source.toLowerCase(), d.slug]));
function escapeHtml(value: string): string { return value.replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!); }
const repositoryOnlyFiles = new Set(['readme.md', 'docs/screenshot-capture.md', 'docs/third-party-notices.txt', 'license']);
function isRepositoryOnlyLink(input: string, source: string): boolean {
  if (!input || input.startsWith('#')) return false;
  const clean = input.split(/[?#]/, 1)[0];
  if (/^https?:/i.test(clean)) {
    const prefix = REPOSITORY + '/blob/main/';
    return clean.startsWith(prefix) && repositoryOnlyFiles.has(decodeURIComponent(clean.slice(prefix.length)).toLowerCase());
  }
  const resolved = resolve(dirname(resolve(repository, source)), decodeURIComponent(clean));
  return repositoryOnlyFiles.has(relative(repository, resolved).replace(/\\/g, '/').toLowerCase());
}
function rewriteUrl(input: string, source: string): string {
  if (!input || /^(?:https?:|mailto:|#)/i.test(input)) return input;
  if (/^(?:javascript|data|vbscript):/i.test(input)) return '#';
  const split = input.search(/[?#]/);
  const path = split < 0 ? input : input.slice(0, split);
  const suffix = split < 0 ? '' : input.slice(split);
  const resolved = resolve(dirname(resolve(repository, source)), decodeURIComponent(path));
  const rel = relative(repository, resolved).replace(/\\/g, '/');
  if (rel.startsWith('../')) return REPOSITORY;
  const route = sourceRoutes.get(rel.toLowerCase());
  if (route) return docUrl(route) + suffix;
  if (rel.startsWith('docs/images/')) return assetUrl('images/' + rel.slice('docs/images/'.length)) + suffix;
  if (rel === 'src/Bunny.App/Assets/bunny-logo.png') return assetUrl('bunny-logo.png');
  return REPOSITORY + '/blob/main/' + rel.split('/').map(encodeURIComponent).join('/') + suffix;
}
function removeRepositoryOnlyReferences(markdown: string, source: string): string {
  const links = /\[([^\]]+)\]\(([^\s)]+)(?:\s+"[^"]*")?\)/g;
  return markdown.split('\n').map(line => {
    const matches = [...line.matchAll(links)];
    if (!matches.some(match => isRepositoryOnlyLink(match[2], source))) return line;
    const remainder = line.replace(links, '').replace(/[|\s]/g, '');
    if (!remainder) return matches.filter(match => !isRepositoryOnlyLink(match[2], source)).map(match => match[0]).join(' | ');
    return line.split(/(?<=[.!?])\s+(?=[A-Z])/u).filter(sentence => ![...sentence.matchAll(links)].some(match => isRepositoryOnlyLink(match[2], source))).join(' ');
  }).join('\n');
}
function rawSource(definition: DocumentDefinition): string {
  let body = readFileSync(resolve(repository, definition.source), 'utf8').replace(/\r\n/g, '\n');
  if (definition.section) {
    const start = body.indexOf('## ' + definition.section + '\n');
    if (start < 0) throw new Error('Missing documentation section: ' + definition.section);
    const rest = body.slice(start + definition.section.length + 4);
    const end = rest.indexOf('\n## ');
    body = end < 0 ? rest : rest.slice(0, end);
  } else {
    body = body.replace(/^# [^\n]+\n/m, '');
  }
  if (definition.slug === 'faq') body = body.replace(/^!\[[^\]]*\]\([^\n]+\)\n/gm, '');
  if (definition.slug === 'get-started') body = body.replace(/### 1\. Install Bunny\n[\s\S]*?(?=\n### 2\.)/, '### 1. Install Bunny\n\n1. Click [Download Bunny for Windows](' + release.installerUrl + '). The installer downloads directly.\n2. Run it and choose installation for yourself or everyone on the computer. Installing for everyone requires Windows administrator approval.\n3. Finish setup, then open **Bunny** from Start or your app launcher.\n4. Settings opens on **How to Use**. Bunny also appears in the system tray; closing Settings leaves it running in the background.\n\nThe current installer is unsigned. Verify that it came from the official Bunny release. Do not disable Windows security protections to install it.\n');
  return removeRepositoryOnlyReferences(body, definition.source);
}
const cache = new Map<string, RenderedDocument>();
export function renderDocument(definition: DocumentDefinition): RenderedDocument {
  const cached = cache.get(definition.slug); if (cached) return cached;
  const headings: Heading[] = [];
  const slugger = new GithubSlugger();
  const parser = new Marked({ gfm: true, breaks: false, renderer: {
    heading({ tokens, depth, text }) {
      const content = this.parser.parseInline(tokens);
      const label = text.replace(/<[^>]+>/g, '').replace(/[*_`]/g, '');
      const id = slugger.slug(label);
      if (depth === 2 || depth === 3) headings.push({ id, text: label, depth });
      return '<h' + depth + ' id="' + escapeHtml(id) + '">' + content + '</h' + depth + '>\n';
    },
    link({ tokens, href, title }) {
      if (isRepositoryOnlyLink(href, definition.source)) return '';
      const url = rewriteUrl(href, definition.source);
      return '<a href="' + escapeHtml(url) + '"' + (/^https?:/i.test(url) ? ' target="_blank" rel="noopener noreferrer"' : '') + (title ? ' title="' + escapeHtml(title) + '"' : '') + '>' + this.parser.parseInline(tokens) + '</a>';
    },
    image({ href, text, title }) {
      const url = rewriteUrl(href, definition.source);
      const dimensions = imageDimensions(url);
      const sources = responsiveScreenshotSources(url);
      const sizing = dimensions ? ' width="' + dimensions.width + '" height="' + dimensions.height + '"' : '';
      const responsive = sources ? ' srcset="' + escapeHtml(sources) + '" sizes="auto, (max-width: 600px) calc(100vw - 48px), 1040px"' : '';
      const image = themedScreenshotMarkup('<img' + sizing + responsive + ' src="' + escapeHtml(url) + '" alt="' + escapeHtml(text) + '" loading="lazy" decoding="async"' + (title ? ' title="' + escapeHtml(title) + '"' : '') + ' />', url);
      return '<a class="screenshot-zoom-link" href="' + escapeHtml(url) + '" target="_blank" rel="noopener noreferrer">' + image + '<span class="settings-shot-caption">Open full size</span></a>';
    },
    html({ text }) {
      return text.replace(/\b(href|src)="([^"]+)"/g, (_all, attribute: string, value: string) => attribute + '="' + escapeHtml(rewriteUrl(value, definition.source)) + '"').replace(/<a\b[^>]*>/gi, tag => /href="https?:/i.test(tag) ? tag.replace(/\s(?:target|rel)="[^"]*"/gi, '').replace(/>$/, ' target="_blank" rel="noopener noreferrer">') : tag);
    },
    table(token) { return '<div class="table-scroll" tabindex="0" role="region" aria-label="Reference table">' + Renderer.prototype.table.call(this, token) + '</div>'; },
  } });
  // Only reviewed repository documents are rendered. No user-submitted Markdown is accepted.
  const raw = rawSource(definition);
  const html = parser.parse(raw, { async: false }) as string;
  const original = readFileSync(resolve(repository, definition.source), 'utf8');
  const originalTitle = definition.section ?? original.match(/^# ([^\r\n]+)/m)?.[1];
  const originalAnchor = originalTitle ? '<span class="anchor-target" id="' + escapeHtml(new GithubSlugger().slug(originalTitle)) + '"></span>' : '';
  const websiteHtml = html.replace(/<p>\s*Back to README\.md\s*<\/p>\s*/gi, '');
  const document = { ...definition, html: originalAnchor + websiteHtml, headings };
  cache.set(definition.slug, document);
  return document;
}
export function getDocuments(): DocumentDefinition[] { return definitions; }
export function getReleaseDocuments(): DocumentDefinition[] { return definitions.filter(d => d.slug.startsWith('releases/')); }
export function renderReadmeSection(section: string): RenderedDocument {
  return renderDocument({ slug: 'dictation-toolkit-content', title: '', description: '', source: 'README.md', section });
}
