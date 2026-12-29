import type { APIRoute } from 'astro';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { readPages, sidebarFromFrontMatter } from '../../sidebar.mjs';

// Serves llms.txt: the summary in docs/site/llms-intro.txt, then every page in sidebar order, with the language pages last.
// Links go to the Markdown source, which AI tools read more easily than HTML.
const content = resolve('../site');
const source = 'https://raw.githubusercontent.com/Stillpoint-Software/hyperbee.xs/main/docs/site/';
const repository = 'https://github.com/Stillpoint-Software/hyperbee.xs';
const packageUrl = 'https://www.nuget.org/packages/Hyperbee.XS';

type Item = { slug?: string; items?: Item[] };
const slugs = (items: Item[]): string[] =>
  items.flatMap((item) => (item.items ? slugs(item.items) : [item.slug!]));

export const GET: APIRoute = () => {
  const pages = new Map(readPages(content).map((page) => [page.slug, page]));
  const lines = (keep: (parent?: string) => boolean) =>
    slugs(sidebarFromFrontMatter(content))
      .map((slug) => pages.get(slug)!)
      .filter((page) => keep(page.parent))
      .map((page) => {
        const title = page.parent && page.parent !== 'Language' ? `${page.parent}: ${page.title}` : page.title;
        return `- [${title}](${source}${page.file}): ${page.description}`;
      })
      .join('\n');

  const text = [
    readFileSync(join(content, 'llms-intro.txt'), 'utf8').trim(),
    '## Docs',
    lines((parent) => parent !== 'Language'),
    '## Language pages',
    lines((parent) => parent === 'Language'),
    '## Links',
    [
      `- [Source](${repository})`,
      `- [NuGet](${packageUrl})`,
      '- [Documentation site](https://stillpoint-software.github.io/hyperbee.xs/)',
      '- [Hyperbee.Expressions](https://stillpoint-software.github.io/hyperbee.expressions/llms.txt): the async, yield, and loop expressions that XS uses',
      '- [Hyperbee.Expressions.Compiler](https://stillpoint-software.github.io/hyperbee.expressions.compiler/llms.txt): the compiler that XS uses',
    ].join('\n'),
  ].join('\n\n');

  return new Response(`${text}\n`, { headers: { 'Content-Type': 'text/plain; charset=utf-8' } });
};
