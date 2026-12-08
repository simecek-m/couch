import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { clickWhenReady, installMock, view } from './mock';
import '@couch/shared/ui';
import '@couch/desktop/desktop.css';
import { App } from '@couch/desktop/App';

installMock();

const v = view();
/** View → settings dialog section. */
const SECTIONS: Record<string, string> = { settings: 'general', appearance: 'look', controller: 'controller', devices: 'devices', phone: 'phone', pair: 'phone', plugins: 'plugins', about: 'about' };
const section = SECTIONS[v];
if (section) {
  clickWhenReady(
    // The gear in the sidebar header (its label changes with the language).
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
