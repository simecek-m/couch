import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { clickWhenReady, installMock, view } from './mock';
import '@couch/shared/ui';
import '@couch/desktop/desktop.css';
import { App } from '@couch/desktop/App';

installMock();

const v = view();
if (v === 'settings' || v === 'pair' || v === 'appearance') {
  clickWhenReady(
    (b) => b.getAttribute('aria-label') === 'Nastavení',
    () => {
      if (v === 'pair') clickWhenReady((b) => b.classList.contains('add-btn'));
      // Sekce Vzhled je na konci panelu: posunout na ni.
      if (v === 'appearance') clickWhenReady((b) => b.classList.contains('theme-tile'), () => document.querySelector('.settings')?.scrollTo(0, 1e6));
    },
  );
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
