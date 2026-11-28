# Theme builder

Dev-only tool for tuning colors. It renders the real desktop and phone screens (dark and light mode) with a fake
backend and lets you change the color variables with a color picker. The result is copied as CSS into
`src/Couch.Web/src/shared/styles.css`.

## Running

```
cd src/Couch.Web
npm run theme-builder
```

Open http://localhost:5180/. Couch.exe does not need to run.

Type check: `npm run typecheck:theme-builder`.

## Why it lives here

- It is not part of the app: it sits outside `src/Couch.Web`, so neither the app build nor its dev server sees it.
- It has no `node_modules` of its own. React and the other libraries come from `src/Couch.Web` (aliases in
  `vite.config.ts`), so the versions always match the app.
- It has no build. `build/publish.ps1` also fails if its code (marker `couch-theme-builder`) shows up in `wwwroot`.
