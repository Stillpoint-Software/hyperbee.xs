import { defineCollection } from 'astro:content';
import { glob } from 'astro/loaders';
import { docsSchema } from '@astrojs/starlight/schema';

// The Markdown lives in docs/site. This project only renders it.
export const collections = {
  docs: defineCollection({
    loader: glob({ base: '../site', pattern: ['**/*.md', '!**/_*/**'] }),
    schema: docsSchema(),
  }),
};
