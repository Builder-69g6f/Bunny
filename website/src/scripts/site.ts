import { initDocsSidebar } from './docs-sidebar';
import { initImageViewer } from './image-viewer';

type Theme = 'dark' | 'light';
const root = document.documentElement;
let theme: Theme = root.dataset.theme === 'light' ? 'light' : 'dark';
let pageController: AbortController | undefined;

function updateThemeControls(): void {
  root.dataset.theme = theme;
  root.dataset.themeInitialized = 'true';
  const light = theme === 'light';
  document.dispatchEvent(new Event('bunny:theme-change'));
  document.querySelectorAll<HTMLButtonElement>('[data-theme-toggle]').forEach(button => {
    const label = light ? 'Switch to dark theme' : 'Switch to light theme';
    button.setAttribute('aria-label', label); button.title = label;
  });
  document.querySelector<HTMLMetaElement>('[data-theme-color]')?.setAttribute('content', light ? '#F5F7F6' : '#101414');
}
function setTheme(value: Theme): void {
  theme = value;
  try { localStorage.setItem('bunny-theme', theme); } catch { /* Keep the in-memory choice when storage is blocked. */ }
  updateThemeControls();
}
function updateNavigation(): void {
  for (const link of document.querySelectorAll<HTMLAnchorElement>('.docs-sidebar a')) {
    const selected = new URL(link.href).pathname === location.pathname;
    link.classList.toggle('selected', selected);
    if (selected) link.setAttribute('aria-current', 'page'); else link.removeAttribute('aria-current');
  }
  for (const link of document.querySelectorAll<HTMLAnchorElement>('[data-docs-link]')) {
    const selected = location.pathname.startsWith(new URL(link.href).pathname);
    link.classList.toggle('active', selected);
    if (selected) link.setAttribute('aria-current', 'true'); else link.removeAttribute('aria-current');
  }
}
function initializePage(): void {
  pageController?.abort();
  pageController = new AbortController();
  const { signal } = pageController;
  updateThemeControls(); updateNavigation();
  initDocsSidebar(signal);
  document.querySelectorAll<HTMLButtonElement>('[data-theme-toggle]').forEach(button => button.addEventListener('click', () => setTheme(theme === 'light' ? 'dark' : 'light'), { signal }));
  const menu = document.querySelector<HTMLDialogElement>('[data-mobile-menu]');
  const menuTrigger = document.querySelector<HTMLButtonElement>('[data-menu-open]');
  if (menu && menuTrigger) {
    menuTrigger.addEventListener('click', () => { menu.showModal(); document.body.classList.add('menu-open'); }, { signal });
    menu.querySelector('[data-menu-close]')?.addEventListener('click', () => menu.close(), { signal });
    menu.addEventListener('click', event => { if (event.target === menu) { const bounds = menu.getBoundingClientRect(); if (event.clientX < bounds.left || event.clientX > bounds.right || event.clientY < bounds.top || event.clientY > bounds.bottom) menu.close(); } }, { signal });
    menu.querySelectorAll('a').forEach(link => link.addEventListener('click', () => menu.close(), { signal }));
    menu.addEventListener('close', () => { document.body.classList.remove('menu-open'); if (!signal.aborted) menuTrigger.focus({ preventScroll: true }); }, { signal });
    const desktop = matchMedia('(min-width: 900px)');
    desktop.addEventListener('change', () => { if (desktop.matches && menu.open) menu.close(); }, { signal });
    signal.addEventListener('abort', () => { if (menu.open) menu.close(); document.body.classList.remove('menu-open'); }, { once: true });
  }
  const demo = document.querySelector<HTMLButtonElement>('[data-demo-toggle]');
  demo?.addEventListener('click', () => {
    const paused = demo.getAttribute('aria-pressed') === 'true';
    demo.setAttribute('aria-pressed', String(!paused));
    demo.setAttribute('aria-label', paused ? 'Play waveform preview' : 'Pause waveform preview');
    document.querySelector('[data-waveform]')?.classList.toggle('paused', paused);
    const label = document.querySelector('[data-demo-label]'); if (label) label.textContent = paused ? 'Bunny is ready' : 'Listening';
    demo.classList.toggle('is-paused', paused);
  }, { signal });
  for (const pre of document.querySelectorAll<HTMLPreElement>('.prose pre')) {
    const code = pre.querySelector('code'); if (!code) continue;
    const button = pre.querySelector<HTMLButtonElement>('.copy-code') ?? document.createElement('button');
    button.type = 'button'; button.className = 'copy-code'; button.textContent = 'Copy'; button.setAttribute('aria-label', 'Copy code block');
    button.addEventListener('click', async () => {
      try { await navigator.clipboard.writeText(code.textContent ?? ''); if (!signal.aborted) button.textContent = 'Copied'; }
      catch { if (!signal.aborted) button.textContent = 'Select and copy'; }
      if (signal.aborted) return;
      const timer = window.setTimeout(() => { button.textContent = 'Copy'; }, 2000);
      signal.addEventListener('abort', () => clearTimeout(timer), { once: true });
    }, { signal });
    pre.append(button);
  }
  if ('IntersectionObserver' in window) {
    const observer = new IntersectionObserver(entries => { for (const entry of entries) { if (entry.isIntersecting) document.querySelectorAll<HTMLAnchorElement>('[data-toc-link]').forEach(a => a.classList.toggle('toc-active', decodeURIComponent(a.hash.slice(1)) === entry.target.id)); } }, { rootMargin: '-100px 0px -60% 0px' });
    document.querySelectorAll('.prose h2[id], .prose h3[id]').forEach(heading => observer.observe(heading));
    signal.addEventListener('abort', () => observer.disconnect(), { once: true });
  }
  initImageViewer(signal);
}
// Global listeners are installed once; page-bound resources are disposed before each swap.
window.addEventListener('storage', event => { if (event.key === 'bunny-theme') { theme = event.newValue === 'light' ? 'light' : 'dark'; updateThemeControls(); } });
document.addEventListener('astro:before-swap', event => {
  event.newDocument.documentElement.dataset.theme = theme;
  event.newDocument.documentElement.dataset.themeInitialized = 'true';
  pageController?.abort();
});
document.addEventListener('astro:after-swap', () => { updateThemeControls(); updateNavigation(); });
document.addEventListener('astro:page-load', initializePage);
