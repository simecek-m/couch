import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { resolve } from 'node:path';

// Two entry pages: /app (the desktop window in WebView2) and /m (the phone). Output goes to Couch.Host/wwwroot,
// from where it is embedded into Couch.exe.
//
// Development: start Couch.exe, then `npm run dev`. The API is proxied to the phone server (COUCH_API, default
// http://127.0.0.1:47900); /app needs the local token, so the desktop is debugged directly in WebView2.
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
