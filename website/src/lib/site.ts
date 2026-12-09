import release from '../data/release.json';
export { release };
export const REPOSITORY = 'https://github.com/Builder-69g6f/Bunny';
const base = import.meta.env.BASE_URL.replace(/\/$/, '');
export function pageUrl(path = ''): string {
  const clean = path.replace(/^\/+|\/+$/g, '');
  return base + '/' + (clean ? clean + '/' : '');
}
export function assetUrl(path: string): string { return base + '/' + path.replace(/^\/+/, ''); }
export interface DocLink { title: string; slug: string; }
export const navigation: { title: string; items: DocLink[] }[] = [
  { title: 'Start here', items: [
    { title: 'Overview', slug: '' }, { title: 'Install & first dictation', slug: 'get-started' },
    { title: 'Download & updates', slug: 'download' },
    { title: 'Google Gemini setup', slug: 'google-gemini' }, { title: 'OpenAI setup', slug: 'openai' },
  ] },
  { title: 'Using Bunny', items: [
    { title: 'Dictation Toolkit', slug: 'dictation-toolkit' }, { title: 'FAQ & troubleshooting', slug: 'faq' },
    { title: 'Privacy & data', slug: 'privacy' }, { title: 'Provider terms', slug: 'provider-terms' },
  ] },
  { title: 'Development', items: [
    { title: 'Release notes', slug: 'releases' },
    { title: 'Contribute', slug: 'contributing' }, { title: 'Architecture', slug: 'architecture' },
    { title: 'Signing & licenses', slug: 'signing' },
  ] },
];
export function docUrl(slug = ''): string { return pageUrl('docs' + (slug ? '/' + slug : '')); }
