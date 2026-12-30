import type { APIRoute } from 'astro';
import { resolve } from 'node:path';
import { readPages } from '../../sidebar.mjs';

// The site published sitemap.xml before it moved to Starlight, which writes sitemap-index.xml.
// Keep the old address working.
export const GET: APIRoute = ({ site }) => {
  const base = new URL(`${import.meta.env.BASE_URL.replace(/\/$/, '')}/`, site);
  const urls = ['', ...readPages(resolve('../site')).map((page) => `${page.slug}.html`)];
  const text = [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">',
    ...urls.map((url) => `  <url><loc>${new URL(url, base)}</loc></url>`),
    '</urlset>',
  ].join('\n');

  return new Response(`${text}\n`, { headers: { 'Content-Type': 'application/xml; charset=utf-8' } });
};
