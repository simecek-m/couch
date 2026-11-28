// Theme builder: a dev tool for tuning colors on Couch's real screens.
// It runs only from the dev server (`npm run theme-builder` in src/Couch.Web) and has no build.
//
// It has no node_modules of its own: React and the other libraries come from src/Couch.Web, so the versions match
// and the previews run a single copy of React. That's why the config imports nothing from npm packages.
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';

const here = fileURLToPath(new URL('.', import.meta.url));
const repo = resolve(here, '../..');
const web = resolve(repo, 'src/Couch.Web');
const modules = resolve(web, 'node_modules');

export default {
  root: here,
  // Cache of pre-bundled libraries next to the app (git ignores it), not in the tool's folder.
  cacheDir: resolve(modules, '.vite-theme-builder'),
  // Safeguard: the tool is never built, not even by mistake.
  build: { outDir: resolve(here, '.no-build'), rollupOptions: { input: {} } },
  resolve: {
    alias: [
      { find: /^@couch\//, replacement: `${resolve(web, 'src')}/` },
      { find: /^(react|react-dom)(\/.*)?$/, replacement: `${modules}/$1$2` },
    ],
    dedupe: ['react', 'react-dom'],
  },
  server: {
    port: 5180,
    strictPort: true,
    fs: { allow: [repo] },
  },
};
