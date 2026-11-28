// Theme builder: vývojový nástroj pro ladění barev na skutečných obrazovkách Couche.
// Spouští se jen z dev serveru (`npm run theme-builder` v src/Couch.Web) a nemá build.
//
// Vlastní node_modules nemá: React a ostatní knihovny bere z src/Couch.Web, aby verze seděly
// a v náhledech běžela jediná kopie Reactu. Proto config nic neimportuje z npm balíčků.
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';

const here = fileURLToPath(new URL('.', import.meta.url));
const repo = resolve(here, '../..');
const web = resolve(repo, 'src/Couch.Web');
const modules = resolve(web, 'node_modules');

export default {
  root: here,
  // Cache předsestavených knihoven u aplikace (git ji ignoruje), ne ve složce nástroje.
  cacheDir: resolve(modules, '.vite-theme-builder'),
  // Pojistka: nástroj se nesestavuje, ani omylem.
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
