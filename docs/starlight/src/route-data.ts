import { defineRouteMiddleware } from '@astrojs/starlight/route-data';

const siteName = 'Hyperbee.XS';

// Finishes the metadata that search engines read:
// - The address of the home page is the site root. Starlight gives /index.html, because pages are built as files.
// - Each page describes itself with JSON-LD.
export const onRequest = defineRouteMiddleware((context) => {
  const { entry, head } = context.locals.starlightRoute;
  if (entry.id === '404') return;

  const canonical = head.find((item) => item.tag === 'link' && item.attrs?.rel === 'canonical');
  const ogUrl = head.find((item) => item.tag === 'meta' && item.attrs?.property === 'og:url');
  if (!canonical?.attrs || !ogUrl?.attrs) throw new Error(`${entry.id}: the page has no canonical link or og:url`);

  const url = String(canonical.attrs.href).replace(/\/index\.html$/, '/');
  canonical.attrs.href = url;
  ogUrl.attrs.content = url;

  const isHome = url.endsWith('/');
  const data = {
    '@context': 'https://schema.org',
    '@type': isHome ? 'WebSite' : 'WebPage',
    ...(isHome && { name: siteName }),
    headline: entry.data.title,
    description: entry.data.description,
    url,
  };
  // Escape "<" so that text such as "</script>" cannot end the script element.
  const content = JSON.stringify(data).replaceAll('<', '\\u003c');
  head.push({ tag: 'script', attrs: { type: 'application/ld+json' }, content });
});
