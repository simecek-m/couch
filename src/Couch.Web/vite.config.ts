import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { resolve } from 'node:path';

// Dvě vstupní stránky: /app (desktopové okno ve WebView2) a /m (telefon). Výstup jde do Couch.Host/wwwroot,
// odkud se vloží do Couch.exe.
//
// Vývoj: spusť Couch.exe a pak `npm run dev`. API se proxuje na server pro telefon (COUCH_API, výchozí
// http://127.0.0.1:47900); pro /app je potřeba lokální token, proto se desktop ladí rovnou ve WebView2.
const api = process.env.COUCH_API ?? 'http://127.0.0.1:47900';

export default defineConfig({
  plugins: [react()],
  base: '/',
  build: {
    outDir: resolve(__dirname, '../Couch.Host/wwwroot'),
    emptyOutDir: true,
    target: 'es2022',
    rollupOptions: {
      input: {
        app: resolve(__dirname, 'app/index.html'),
        m: resolve(__dirname, 'm/index.html'),
      },
    },
  },
  server: {
    proxy: {
      '/api': api,
      '/ws': { target: api.replace(/^http/, 'ws'), ws: true },
    },
  },
});
