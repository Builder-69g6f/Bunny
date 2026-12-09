export function initDocsSidebar(signal: AbortSignal): void {
  const shell = document.querySelector<HTMLElement>('.docs-shell');
  const panel = shell?.querySelector<HTMLElement>('.docs-sidebar');
  const button = shell?.querySelector<HTMLButtonElement>('[data-sidebar-toggle]');
  if (!shell || !panel || !button) return;
  let expanded = true;
  const desktop = matchMedia('(min-width: 900px)');
  button.hidden = false;
  function render(): void {
    shell!.dataset.sidebar = expanded ? 'expanded' : 'collapsed';
    panel!.hidden = !expanded;
    button!.setAttribute('aria-expanded', String(expanded));
    const label = expanded ? 'Hide documentation sidebar' : 'Show documentation sidebar';
    button!.setAttribute('aria-label', label); button!.title = label;
  }
  button.addEventListener('click', () => {
    expanded = !expanded;
    render();
  }, { signal });
  panel.querySelectorAll<HTMLAnchorElement>('a').forEach(link => {
    if (link.getAttribute('aria-current') === 'page') link.closest('details')?.setAttribute('open', '');
  });
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && !event.defaultPrevented && !document.querySelector('dialog[open]') && !desktop.matches && expanded) {
      expanded = false; render(); button.focus({ preventScroll: true });
    }
  }, { signal });
  render();
}