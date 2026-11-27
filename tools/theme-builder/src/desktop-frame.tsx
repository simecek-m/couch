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
    // Ozubené kolo v hlavičce postranního panelu (popisek se mění s jazykem).
    (b) => b.matches('.brand .icon-btn'),
    () => {
      if (v === 'pair') clickWhenReady((b) => b.classList.contains('add-btn'));
      // Sekce Vzhled je dole v panelu: posunout na ni.
      if (v === 'appearance') clickWhenReady((b) => b.classList.contains('theme-tile'), () => document.querySelector('.theme-grid')?.scrollIntoView({ block: 'center' }));
    },
  );
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
