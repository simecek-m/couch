import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { clickWhenReady, installMock, view } from './mock';
import '@couch/shared/ui';
import '@couch/desktop/desktop.css';
import { App } from '@couch/desktop/App';

installMock();

const v = view();
/** Pohled → sekce dialogu nastavení. */
const SECTIONS: Record<string, string> = { settings: 'general', appearance: 'look', controller: 'controller', devices: 'devices', phone: 'phone', pair: 'phone', about: 'about' };
const section = SECTIONS[v];
if (section) {
  clickWhenReady(
    // Ozubené kolo v hlavičce postranního panelu (popisek se mění s jazykem).
    (b) => b.matches('.brand .icon-btn'),
    () =>
      clickWhenReady(
        (b) => b.dataset.section === section,
        () => {
          if (v === 'pair') clickWhenReady((b) => b.classList.contains('add-btn'));
        },
      ),
  );
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
