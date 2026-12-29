import { defineConfig } from 'astro/config';
import starlight from '@astrojs/starlight';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { sidebarFromFrontMatter } from './sidebar.mjs';

const content = fileURLToPath(new URL('../site', import.meta.url));

// Color xs code blocks with the grammar of the VS Code extension.
const xs = JSON.parse(readFileSync(new URL('../../vscode/syntaxes/xs.tmLanguage.json', import.meta.url), 'utf8'));

export default defineConfig({
  site: 'https://stillpoint-software.github.io',
  base: '/hyperbee.xs',
  // Emit page.html rather than page/index.html, so published links keep working.
  build: { format: 'file' },
  integrations: [
    starlight({
      title: 'Hyperbee XS',
      description: 'XS is a C#-like scripting language for .NET that compiles scripts to delegates and expression trees at runtime.',
      logo: { light: './src/assets/hyperbee-light.svg', dark: './src/assets/hyperbee-dark.svg' },
      social: [
        { icon: 'github', label: 'GitHub', href: 'https://github.com/Stillpoint-Software/hyperbee.xs' },
      ],
      editLink: { baseUrl: 'https://github.com/Stillpoint-Software/hyperbee.xs/edit/main/docs/starlight/' },
      markdown: { processedDirs: ['../site'] },
      // Shiki has no ebnf grammar, so the grammar page shows plain text.
      expressiveCode: { shiki: { langs: [{ ...xs, name: 'xs' }], langAlias: { ebnf: 'txt' } } },
      customCss: [
        '@fontsource-variable/outfit',
        '@fontsource-variable/jetbrains-mono',
        './src/styles/hyperbee.css',
      ],
      routeMiddleware: './src/route-data.ts',
      components: {
        PageTitle: './src/components/PageTitle.astro',
        Footer: './src/components/Footer.astro',
      },
      sidebar: sidebarFromFrontMatter(content),
    }),
  ],
});
