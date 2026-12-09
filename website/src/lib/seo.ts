import { assetUrl, docUrl, pageUrl, REPOSITORY, release } from './site';

interface PageMetadata { title: string; description: string; label: string; }
export interface Breadcrumb { name: string; path: string; }
const pages: Record<string, PageMetadata> = {
  '': { title: 'Bunny | Free Voice Typing & Dictation for Windows', description: 'Voice typing for Windows with English and Hinglish support. Use your Gemini or OpenAI API key. Bunny is free; API-provider costs and quotas are separate.', label: 'Home' },
  'docs': { title: 'Bunny Documentation | Windows Dictation Setup & Help', description: 'Install Bunny, connect a Gemini or OpenAI API key, choose a dictation shortcut, and find voice commands, privacy information and troubleshooting help.', label: 'Docs' },
  'docs/get-started': { title: 'Install Bunny & Start Voice Typing on Windows', description: 'Download Bunny for Windows, add your own Gemini or OpenAI API key, set a shortcut and make your first dictation. No programming is required.', label: 'Get started' },
  'docs/google-gemini': { title: 'Google Gemini API Key Setup for Bunny | Windows Dictation', description: 'Create a dedicated Bunny project and Gemini API key, save it in Bunny Settings and try dictation. Check Google’s eligibility, quota and pricing first.', label: 'Google Gemini setup' },
  'docs/openai': { title: 'OpenAI API Key Setup for Bunny | Billing & Dictation', description: 'Create an OpenAI project and API key, review paid API billing and connect Bunny. API charges are separate from ChatGPT subscriptions.', label: 'OpenAI setup' },
  'docs/dictation-toolkit': { title: 'Bunny Keyboard Shortcuts & Voice Formatting Commands', description: 'Learn Bunny’s hold-to-dictate and double-tap controls, Settings shortcut, and spoken commands for line breaks, headings, punctuation and lists.', label: 'Dictation Toolkit' },
  'docs/faq': { title: 'Bunny FAQ | Fix Dictation, Microphone & Clipboard Issues', description: 'Troubleshoot missing text, API failures, microphone problems, shortcuts, clipboard delivery and saved history in the Bunny Windows dictation app.', label: 'FAQ' },
  'docs/privacy': { title: 'Bunny Privacy | Audio, API Keys, Clipboard & Local History', description: 'Understand Bunny’s direct provider uploads, local API-key protection, temporary files, optional history, clipboard behavior and privacy limitations.', label: 'Privacy & data' },
  'docs/provider-terms': { title: 'Bunny API Providers | Gemini & OpenAI Costs and Eligibility', description: 'Review Gemini and OpenAI eligibility, free-quota conditions, paid API usage and fallback costs before choosing a provider for Bunny dictation.', label: 'Provider terms' },
  'docs/download': { title: 'Download Bunny for Windows | Free Dictation App', description: 'Download Bunny’s Windows x64 installer directly. Review Windows requirements, unsigned-installer guidance, updates and the published SHA256 checksum.', label: 'Download & updates' },
  'docs/releases': { title: 'Bunny Release Notes | Windows App Updates & Changes', description: 'Read Bunny’s Windows app release history, newest first, with detailed changes, validation notes and compatibility information for each version.', label: 'Release notes' },
  'docs/contributing': { title: 'Contribute to Bunny | Build & Test the Windows App', description: 'Set up the Bunny C# and WPF project, run relevant tests, update documentation and prepare a focused pull request with versioned release notes.', label: 'Contribute' },
  'docs/architecture': { title: 'Bunny Architecture | Windows Dictation Pipeline & Design', description: 'Explore Bunny’s Windows application structure, audio and provider pipeline, text delivery, storage, shortcuts and implementation constraints.', label: 'Architecture' },
  'docs/signing': { title: 'Bunny Installer Signing & Release Verification', description: 'Learn how Bunny’s Windows installer is packaged and verified, what unsigned releases mean, and how signing and release checks are handled.', label: 'Signing & releases' },
};

export function routeKey(pathname: string): string {
  const base = import.meta.env.BASE_URL.replace(/\/$/, '');
  const path = base && (pathname === base || pathname.startsWith(base + '/')) ? pathname.slice(base.length) : pathname;
  return path.replace(/^\/+|\/+$/g, '');
}
export function getPageMetadata(pathname: string, title?: string, description?: string): PageMetadata {
  const key = routeKey(pathname);
  if (pages[key]) return pages[key];
  const version = key.match(/^docs\/releases\/(\d+\.\d+\.\d+)$/)?.[1];
  if (version) return { title: 'Bunny ' + version + ' Release Notes | Windows Dictation App', description: 'Read the changes, verification results, compatibility notes and known limitations for Bunny ' + version + ', the Windows voice-typing and dictation app.', label: 'Bunny ' + version };
  return { title: title ? title.replace(/\.$/, '') + ' | Bunny' : pages[''].title, description: description ?? pages[''].description, label: title?.replace(/\.$/, '') ?? 'Bunny' };
}
export function getBreadcrumbs(pathname: string): Breadcrumb[] {
  const key = routeKey(pathname);
  if (key !== 'docs' && !key.startsWith('docs/')) return [];
  const crumbs: Breadcrumb[] = [{ name: 'Home', path: pageUrl() }, { name: 'Docs', path: docUrl() }];
  if (key === 'docs') return crumbs;
  if (key.startsWith('docs/releases/')) crumbs.push({ name: 'Release notes', path: docUrl('releases') });
  crumbs.push({ name: getPageMetadata(pathname).label, path: pageUrl(key) });
  return crumbs;
}
export function structuredData(site: URL, pathname: string, metadata: PageMetadata): Record<string, unknown> {
  const absolute = (path: string) => new URL(path, site).href;
  const home = absolute(pageUrl());
  const canonical = absolute(pathname);
  const websiteId = home + '#website';
  const appId = home + '#application';
  const crumbs = getBreadcrumbs(pathname);
  const graph: Record<string, unknown>[] = [
    { '@type': 'WebSite', '@id': websiteId, name: 'Bunny', alternateName: 'Bunny for Windows', url: home, description: pages[''].description, inLanguage: 'en' },
    { '@type': 'WebPage', '@id': canonical + '#webpage', url: canonical, name: metadata.title, description: metadata.description, inLanguage: 'en', isPartOf: { '@id': websiteId }, ...((routeKey(pathname) === '' || routeKey(pathname) === 'docs/download') ? { mainEntity: { '@id': appId } } : {}), ...(crumbs.length ? { breadcrumb: { '@id': canonical + '#breadcrumb' } } : {}) },
  ];
  if (crumbs.length) graph.push({ '@type': 'BreadcrumbList', '@id': canonical + '#breadcrumb', itemListElement: crumbs.map((crumb, index) => ({ '@type': 'ListItem', position: index + 1, name: crumb.name, item: absolute(crumb.path) })) });
  const key = routeKey(pathname);
  if (key === '' || key === 'docs/download') {
    graph.push({
      '@type': 'SoftwareApplication', '@id': appId, name: 'Bunny',
      description: 'A free, open-source Windows dictation app for English and Roman-script Hinglish, using the user’s own Gemini or OpenAI API key. Provider charges and quotas are separate.',
      url: home, applicationCategory: 'ProductivityApplication',
      operatingSystem: 'Windows 10 (version 2004 or newer) or Windows 11, x64',
      softwareRequirements: 'Microphone, internet connection, and an eligible Gemini or OpenAI API key',
      softwareVersion: release.version, downloadUrl: release.installerUrl,
      installUrl: absolute(docUrl('get-started')), releaseNotes: absolute(docUrl('releases')),
      image: absolute(assetUrl('bunny-logo.png')),
      screenshot: [absolute(assetUrl('images/bunny-keyboard.png')), absolute(assetUrl('images/bunny-api-keys.png'))],
      isAccessibleForFree: true,
      offers: { '@type': 'Offer', price: 0, priceCurrency: 'USD', url: absolute(docUrl('download')), description: 'The Bunny application is free. AI-provider API usage has separate costs, quotas and eligibility conditions.' },
      sameAs: REPOSITORY,
    });
  }
  return { '@context': 'https://schema.org', '@graph': graph };
}
export function serializeStructuredData(data: Record<string, unknown>): string {
  return JSON.stringify(data).replace(/</g, '\\u003c').replace(/\u2028/g, '\\u2028').replace(/\u2029/g, '\\u2029');
}
