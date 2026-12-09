# Bunny website

The Bunny landing page and documentation site, built with **Astro, Tailwind CSS, and TypeScript** from the approved Penpot desktop/mobile designs.

All website source, configuration, tests and deployment preparation live in this folder. This is the website's version, separate from the Windows application's release version.

## To run locally

Use Node.js **22.23.4 or newer** and npm. From this folder:

```powershell
npm ci
npm run dev
```

Open **http://127.0.0.1:4321/Bunny/**. The development server prints the exact address.

Check and build:

```powershell
npm run check
npm run build
npm run preview
```

The static site is generated in `dist/`. It does not require a production Node server.

Run browser checks after building:

```powershell
npm test
```

Tests use an isolated, headless installation of **Google Chrome** already installed on the machine. They do not use your personal browser profile or signed-in accounts. If Chrome is unavailable, install it or explicitly configure a suitable Playwright browser in `playwright.config.ts`.

## Pages and source content

- `src/pages/index.astro`: the landing page.
- `src/pages/docs/`: overview, downloads, toolkit, release list and generated document routes.
- `src/layouts/`: shared page and Finder-style documentation layouts.
- `src/styles/global.css`: responsive layout and both theme palettes.
- `src/scripts/site.ts`: theme, menu, waveform preview and code-copy interactions.
- `src/lib/documents.ts`: reads and renders the existing repository Markdown at build time.

The source of truth for user/developer guides remains the parent repository's **docs and versioned release notes**. Selected setup and spoken-command sections are also read from the README; the full README, screenshot-capture guide, third-party notices and MIT license document are not published as website pages. Do not copy those Markdown files into this folder. The setup overview adapts its download step for the website's direct installer button. The Dictation Toolkit reads its spoken-command section from the README. The FAQ still follows the repository's rule that its Markdown and app versions must stay synchronized.

When a document is added, register its title and route in `src/lib/documents.ts` and, if appropriate, navigation in `src/lib/site.ts`. Versioned Markdown files in `../docs/changes/` are discovered automatically. Restart the dev server or rebuild after changing shared documents.

`tools/sync-assets.ts` runs before dev/build. It copies the original mascot and an explicit allowlist of API keys, Keyboard and Dictation Toolkit screenshots into ignored `public/` build inputs. Dark screenshots come from `../docs/images/`; matching light screenshots live in `assets/screenshots/`. The full-size settings sources contain 2080 x 1440 pixels rendered directly from WPF at 192 DPI, preserving the 1040 x 720 logical layout. Native captures at 1040, 1300, 1560 and 1820 pixels in assets/screenshots preserve text rasterization at 100%, 125%, 150% and 175% Windows display scales; the full-size source covers 200%. The sync tool encodes those native widths losslessly without resizing their text and creates smaller mobile derivatives, optimized logo sizes, a favicon and the font license. The browser chooses a suitable width for its display size and pixel density; mobile does not need to download the full desktop source. Full-size PNG originals remain available in the screenshot viewer.

The generated `src/data/image-dimensions.json` stays in source control so a clean checkout can run type checks before building. Regenerate it with `node tools/sync-assets.ts` after changing screenshots. Every lazy-loaded image must declare intrinsic dimensions. Use Markdown image syntax for documentation screenshots so the renderer supplies dimensions, theme variants, responsive sources and the full-size link at build time.

No keys, recordings, application settings or private planning files are read or copied.

## Installer download

Every primary download button links **directly to the official GitHub release asset**, not the release listing. GitHub delivers the installer as a file download. A browser may still ask where to save it, and Windows may show an unsigned-installer warning. Downloading does not execute or install the program.

`src/data/release.json` records the installer URL, version, release link and SHA256.

Before publishing a new website build:

```powershell
npm run sync-release
npm run build
```

The refresh command reads the latest published GitHub release, validates that it contains Bunny's Windows x64 installer, and retrieves its checksum. It fails without replacing metadata if the release lookup is unusable. Normal builds use the checked-in metadata, allowing reproducible builds without GitHub network access.

## Themes and privacy

Dark is the default for first-time visitors, including when their operating system uses light mode. An explicit Light/Dark choice is stored in this browser's local storage and applied before the page paints. If storage is blocked, the choice remains in memory while navigating within the site. A full reload can reset it to dark.

Fonts, mascot and screenshots are self-hosted. There are no analytics scripts, microphone recording, API-key forms, or Bunny AI requests on the website. The overlay waveform is a visual preview only. Clicking a provider link or a GitHub download takes the visitor to that external service. The app's separate audio/data rules remain in the rendered privacy guide.

## GitHub Pages

The default site origin is `https://builder-69g6f.github.io` and its base path is `/Bunny`. Internal routes, images, fonts, the sitemap and canonical URLs respect that base path.

For a custom domain or different repository, set `SITE_URL` and `WEBSITE_BASE_PATH` while building. For a domain hosted at its root, use `WEBSITE_BASE_PATH=/`.

The active workflow is [website.yml](../.github/workflows/website.yml) in the repository's GitHub Actions directory. This is the hosting integration; website source remains in this folder.

GitHub Pages must use **GitHub Actions** as its source. The workflow runs for relevant pushes to main, published application releases or a manual dispatch. It installs pinned dependencies, checks the source, refreshes installer metadata, builds the static website and deploys only website/dist. It does not upload app secrets, source archives, recordings or local context.

Before pushing, review changes, run the relevant checks and obtain any publication approval required by the maintainer. For a different repository or domain, update the build environment and Pages configuration together.

## Validation

The browser suite checks generated pages and internal anchors, public images, theme defaults/persistence, blocked storage, mobile navigation and focus, a one-click download fixture, the waveform preview, responsive widths, and the branded 404.

Screenshots and browser reports are written under ignored `test-results/` and `playwright-report/` folders. Never add real API keys or private recordings to website fixtures.

The tests also cover client-side navigation, per-page sidebar reset, external-link behavior, theme-matched screenshot viewing, image layout stability and search metadata. App release notes remain in the parent repository.

## Navigation and interactions

Astro ClientRouter updates internal pages without reloading the browser document. The header, footer and Docs sidebar persist; route content, active links, metadata and structured data update. Direct links, anchors, Back/Forward and no-JavaScript navigation remain usable. There is no React dependency.

Each Docs page opens with an expanded sidebar, including history navigation. Collapsing affects only the current page. On desktop the article expands into the available space; on mobile the sidebar sits below the breadcrumb toolbar and pushes content down. The landing header stays sticky; the Docs header scrolls normally.

Global theme/routing listeners are installed once. Page-specific listeners and observers initialize on `astro:page-load` and use an AbortController to clean up before a swap. Incoming pages receive the current theme before rendering. Preserve this lifecycle when adding interactive features.

Content stays stationary on load and scroll. Motion is limited to explicit screenshot zoom, subtle control feedback and the pausable waveform preview. Respect reduced-motion preferences, keyboard focus and ordinary modified clicks. Screenshot links and captions are rendered at build time; the browser only enhances them with the viewer.

## Performance audits

After building, start `npm run preview -- --port 4323` in another terminal, then run `npm run audit`. The runner audits the landing page, Docs overview, Gemini guide and downloads in mobile and desktop modes using an isolated headless Chrome profile. Set `AUDIT_BROWSER_PATH` to a browser executable (for example Microsoft Edge) to audit that browser instead of the default Chrome. Set `AUDIT_ORIGIN` if the preview uses another address, and `WEBSITE_BASE_PATH` if the base path differs.

HTML/JSON reports are written under ignored `audit-reports/`. Scores depend on the machine and browser; dated local results are not release guarantees. See [SEO.md](SEO.md) for the publication and Search Console checklist.

## Local context and generated files

The `local-context/` folder stores implementation research, historical measurements and superseded notes for local reference. It is ignored by Git and is not website content. Dependencies, build output, browser reports and research captures are also ignored. Keep reusable source, tests, tools, active screenshot sources and documentation in version control.

## Font license

Inter Tight is distributed under the SIL Open Font License 1.1. Every build includes its complete copyright and license notice at the site's licenses/inter-tight.txt path. The font remains under its own license.

## Search engine optimization

Descriptive search metadata, canonical URLs, application and breadcrumb JSON-LD, social previews, an XML sitemap and error-page indexing controls are implemented. See [SEO.md](SEO.md) for the local verification and the remaining publication/Search Console checklist. Local checks do not guarantee Google indexing or rankings.

## Change index

Use one detailed release-note file per website version under `docs/changes/`, separate from Windows app versions. Include behavior changes, compatibility notes and verification. Add the newest version at the top of this index. Do not create a separate changelog.

| Version | Changes |
| --- | --- |
| [1.0.0](docs/changes/1.0.0.md) | Initial website, documentation workspace, themes, downloads, SEO and source cleanup |
