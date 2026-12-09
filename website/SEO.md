# Website SEO

This file is maintainer documentation. It is not published as a website page.

## Implemented on-site

- Descriptive, unique search titles and meta descriptions for every public route, including each version's release notes.
- Canonical URLs using the configured public site origin and repository base path.
- Static, indexable HTML with a single main heading, descriptive image alternatives, accessible navigation and ordinary crawlable links.
- Matching visible breadcrumbs and BreadcrumbList structured data on documentation pages.
- WebSite and WebPage JSON-LD, plus SoftwareApplication data on the landing and download pages.
- Accurate application version, operating system, requirements, direct installer URL and a zero-price offer for Bunny itself. API-provider costs remain explicitly separate.
- Open Graph and Twitter metadata using the original Bunny mascot.
- Index/follow directives for public pages and noindex on 404 responses. Removed repository-only docs are not generated or listed in the sitemap.
- An XML sitemap listing exactly the public canonical pages.
- Self-hosted fonts, a preloaded Latin variable font, and small generated logo/favicon assets. Original artwork and the social image are preserved.
- No dummy User guide controls, removed-document links, keyword stuffing, invented ratings or fabricated reviews.

Google's SoftwareApplication rich-result eligibility has additional rating/review requirements. Bunny has no published rating data to substantiate, so these properties are omitted. This schema describes the real application; it does not claim eligibility for star ratings or guarantee a rich result. Standard indexing does not require such ratings.

## Verification

Run from this folder after installing dependencies:

```powershell
npm run check
npm run build
npm test
```

The SEO browser checks verify unique titles/descriptions, canonical and social metadata, JSON parsing and expected schema fields, breadcrumb consistency, sitemap coverage, removed-page 404/noindex behavior, and the absence of obsolete guide links. Other browser checks cover delivery links, images, responsive layout, keyboard navigation and both themes.

These are local technical checks, not a completed live Google Rich Results Test or Search Console verification.

## Publication checklist

1. Confirm the final public address. Set SITE_URL and WEBSITE_BASE_PATH before building if the address differs from the default GitHub Pages project URL.
2. Deploy the built website over HTTPS and confirm that public routes return 200, removed/unknown routes return 404, and assets and canonical URLs use the final address.
3. Verify ownership in Google Search Console. Add the appropriate URL-prefix property for the project site, or a domain property for a domain you control.
4. Submit the public sitemap URL, such as https://builder-69g6f.github.io/Bunny/sitemap.xml.
5. Use URL Inspection for the homepage and key setup/download pages. Check crawling, indexing, canonical selection and mobile rendering.
6. Run Google's Rich Results Test against the public URL and review the real output without adding unsupported claims to satisfy warnings.
7. Check real performance and Core Web Vitals after publication. Local browser tests do not establish field performance.
8. Monitor actual queries, useful content and incoming links over time. SEO does not guarantee a position in Google Search.

Search engines read robots.txt at the domain root. On a GitHub Pages project path such as /Bunny/, the generated /Bunny/robots.txt does not replace https://builder-69g6f.github.io/robots.txt. Explicit page-level robots metadata and a directly submitted sitemap remain applicable. If a root custom domain is used, the generated robots.txt can live at the expected root.

Do not publish real API keys, private recordings, fabricated testimonials or keyword-only hidden text.

## Official references

- [Google SEO starter guide](https://developers.google.com/search/docs/fundamentals/seo-starter-guide)
- [SoftwareApplication structured data](https://developers.google.com/search/docs/appearance/structured-data/software-app)
- [Breadcrumb structured data](https://developers.google.com/search/docs/appearance/structured-data/breadcrumb)
- [Title links](https://developers.google.com/search/docs/appearance/title-link)
