// The order and titles of the pages in llms.txt: what a reader needs first comes first, and language pages go from
// basics to advanced. The sidebar order comes from front matter instead.
// A page that is missing here is still listed, at the end of its section, under its own title.
const order = [
  ['language/language', 'Language reference'],
  ['language/grammar', 'Grammar'],
  ['running-scripts', 'Running scripts'],
  ['examples', 'Examples'],
  ['comparison', 'Comparison'],
  ['expression-trees', 'Expression trees'],
  ['extensions', 'Extensions'],
  ['debugging', 'Debugging'],
  ['vscode', 'VS Code'],
  ['warnings', 'Warnings'],
  ['cli/cli', 'Command line tool'],
  ['interactive', 'Notebooks'],
  ['language/variables', 'Variables'],
  ['language/type-system', 'Type system'],
  ['language/literals', 'Literals and comments'],
  ['language/string-interpolation', 'String interpolation'],
  ['language/tuples', 'Tuples'],
  ['language/lists', 'Lists'],
  ['language/anonymous-objects', 'Anonymous objects'],
  ['language/objects-and-arrays', 'Objects and arrays'],
  ['language/generics', 'Generics'],
  ['language/operators', 'Operators'],
  ['language/members-and-indexers', 'Members and indexers'],
  ['language/casting', 'Casting'],
  ['language/type-operators', 'Typeof, nameof, sizeof and default'],
  ['language/blocks-and-scope', 'Blocks and scope'],
  ['language/conditionals', 'Conditionals'],
  ['language/switch', 'Switch'],
  ['language/pattern-matching', 'Pattern matching'],
  ['language/for', 'For'],
  ['language/foreach', 'Foreach'],
  ['language/while', 'While'],
  ['language/loop', 'Loop and do'],
  ['language/goto', 'Goto'],
  ['language/try-catch-finally', 'Try, catch and finally'],
  ['language/using-statement', 'Using'],
  ['language/lock', 'Lock'],
  ['language/lambdas', 'Lambdas'],
  ['language/local-functions', 'Local functions'],
  ['language/method-calls', 'Method calls'],
  ['language/async-await', 'Async and await'],
  ['language/yield', 'Yield'],
  ['language/using-directive', 'Using directive'],
  ['language/package-directive', 'Package'],
  ['language/source-directive', 'Source'],
  ['language/inject', 'Inject'],
  ['language/config', 'Config'],
];

const position = new Map(order.map(([slug], index) => [slug, index]));
const titles = new Map(order);

// Takes the pages in sidebar order. Returns them in llms.txt order, each with its llms.txt title.
export function llmsPages(pages) {
  const slugs = new Set(pages.map((page) => page.slug));
  for (const slug of titles.keys()) {
    if (!slugs.has(slug)) throw new Error(`llms-order.mjs: there is no page ${slug}.md`);
  }

  // sort is stable, so pages that are missing from the list keep their sidebar order.
  return pages
    .map((page) => ({ ...page, llmsTitle: titles.get(page.slug) ?? defaultTitle(page) }))
    .sort((a, b) => rank(a) - rank(b));
}

const rank = (page) => position.get(page.slug) ?? order.length;

const defaultTitle = (page) =>
  page.parent && page.parent !== 'Language' ? `${page.parent}: ${page.title}` : page.title;
