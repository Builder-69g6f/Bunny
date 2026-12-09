// A deliberate click-to-zoom interaction. Page content never animates on load or scroll.
export function initImageViewer(signal: AbortSignal): void {
  if (!('HTMLDialogElement' in window)) return;
  const preference = matchMedia('(prefers-reduced-motion: reduce)');
  const dialog = document.createElement('dialog');
  dialog.className = 'image-viewer';
  dialog.setAttribute('aria-label', 'Screenshot viewer');
  dialog.innerHTML = '<div class="image-viewer-toolbar"><p class="image-viewer-title"></p><a class="image-viewer-original" target="_blank" rel="noopener noreferrer">Open original &#8599;</a><button class="icon-button" type="button" aria-label="Close screenshot viewer">&times;</button></div><div class="image-viewer-stage"></div>';
  const image = document.createElement('img');
  const stage = dialog.querySelector('.image-viewer-stage')!;
  const title = dialog.querySelector('.image-viewer-title')!;
  const original = dialog.querySelector<HTMLAnchorElement>('.image-viewer-original')!;
  const closeButton = dialog.querySelector<HTMLButtonElement>('button')!;
  let source: HTMLImageElement | null = null;
  let trigger: HTMLAnchorElement | null = null;
  let effect: Animation | undefined;
  let closing = false;
  function clearEffect(): void { effect?.cancel(); effect = undefined; }
  function sourceTransform(): string {
    if (!source) return 'none';
    const from = source.getBoundingClientRect();
    const to = image.getBoundingClientRect();
    if (!from.width || !to.width || from.bottom < 0 || from.top > innerHeight) return 'none';
    return 'translate(' + (from.x + from.width / 2 - to.x - to.width / 2) + 'px,' + (from.y + from.height / 2 - to.y - to.height / 2) + 'px) scale(' + from.width / to.width + ',' + from.height / to.height + ')';
  }
  function settle(): void {
    clearEffect();
    dialog.close();
    document.body.classList.remove('image-viewer-open');
    closing = false;
    trigger?.focus({ preventScroll: true });
  }
  function close(): void {
    if (closing || !dialog.open) return;
    closing = true;
    clearEffect();
    if (preference.matches || typeof image.animate !== 'function' || document.hidden) { settle(); return; }
    effect = image.animate([{ transform: 'none', opacity: 1 }, { transform: sourceTransform(), opacity: .35 }], { duration: 180, easing: 'cubic-bezier(.4,0,1,1)', fill: 'forwards' });
    effect.finished.then(settle, () => {});
  }
  const links = [...document.querySelectorAll<HTMLAnchorElement>('.settings-shot > a,.screenshot-zoom-link')];
  // Screenshot links and captions are rendered at build time, including without JavaScript.
  for (const link of links) {
    const initial = link.querySelector('img');
    if (!initial) continue;
    link.setAttribute('aria-haspopup', 'dialog');
    link.removeAttribute('aria-label');
    const hint = link.querySelector('.sr-only');
    if (hint) hint.textContent = ' (opens screenshot viewer)';
    link.addEventListener('click', async event => {
      // Preserve normal new-tab/save behavior and the original image URL.
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
      event.preventDefault();
      const screenshot = visibleScreenshot(link);
      if (!screenshot) return;
      link.setAttribute('aria-busy', 'true');
      screenshot.loading = 'eager';
      try { await screenshot.decode(); } catch { link.removeAttribute('aria-busy'); return; }
      link.removeAttribute('aria-busy');
      if (signal.aborted) return;
      if (dialog.open) return;
      clearEffect(); source = screenshot; trigger = link;
      image.src = screenshot.src; image.alt = screenshot.alt;
      try { await image.decode(); } catch { return; }
      if (signal.aborted) return;
      stage.append(image);
      title.textContent = link.closest('figure')?.querySelector('.settings-shot-caption')?.childNodes[0]?.textContent?.trim() || 'Bunny screenshot';
      original.href = link.href;
      document.body.classList.add('image-viewer-open');
      document.body.append(dialog);
      dialog.showModal(); closeButton.focus({ preventScroll: true });
      // Cached images have the same intrinsic ratio; explicit dimensions avoid decode-time reflow.
      image.width = Number(screenshot.getAttribute('width')) || screenshot.naturalWidth || screenshot.width;
      image.height = Number(screenshot.getAttribute('height')) || screenshot.naturalHeight || screenshot.height;
      image.style.setProperty('--image-ratio', String(image.width / image.height));
      if (!preference.matches && typeof image.animate === 'function') {
        effect = image.animate([{ transform: sourceTransform(), opacity: .55 }, { transform: 'none', opacity: 1 }], { duration: 280, easing: 'cubic-bezier(.16,1,.3,1)' });
        effect.finished.then(clearEffect, () => {});
      }
    }, { signal });
  }
  function visibleScreenshot(link: HTMLAnchorElement): HTMLImageElement | undefined {
    return link.querySelector<HTMLImageElement>('img[data-theme-image="' + (document.documentElement.dataset.theme === 'light' ? 'light' : 'dark') + '"]') ?? link.querySelector<HTMLImageElement>('img') ?? undefined;
  }
  function syncTheme(): void {
    for (const link of links) {
      const selected = visibleScreenshot(link);
      if (selected) link.href = selected.src;
    }
    if (dialog.open && trigger) {
      const selected = visibleScreenshot(trigger);
      if (selected) { clearEffect(); source = selected; image.src = selected.src; original.href = trigger.href; }
    }
  }
  syncTheme();
  document.addEventListener('bunny:theme-change', syncTheme, { signal });
  closeButton.addEventListener('click', close, { signal });
  dialog.addEventListener('cancel', event => { event.preventDefault(); close(); }, { signal });
  dialog.addEventListener('click', event => { if (event.target === dialog || (event.target as Element).classList.contains('image-viewer-stage')) close(); }, { signal });
  dialog.addEventListener('close', () => { clearEffect(); document.body.classList.remove('image-viewer-open'); closing = false; }, { signal });
  preference.addEventListener('change', () => { if (preference.matches) { clearEffect(); if (closing) settle(); } }, { signal });
  window.addEventListener('resize', () => { clearEffect(); if (closing) settle(); }, { signal });
  document.addEventListener('visibilitychange', () => { if (document.hidden && dialog.open) settle(); }, { signal });
  signal.addEventListener('abort', () => { clearEffect(); if (dialog.open) dialog.close(); dialog.remove(); document.body.classList.remove('image-viewer-open'); }, { once: true });
}
