import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { clickWhenReady, installMock, view } from './mock';
import '@couch/shared/ui';
import '@couch/phone/phone.css';
import { App } from '@couch/phone/App';

// The phone shows pairing and "unpaired" only without a token (a paired phone is redirected from /m/pair to the presets).
const v = view();
installMock({ paired: v !== 'pair' && v !== 'pair-confirm' && v !== 'unpaired' });

// The phone routes by path; for the preview we set the path before the first render.
if (['control', 'mouse', 'keyboard', 'pair'].includes(v)) history.replaceState(null, '', `/m/${v}`);
// Pairing confirmation: the phone, as after scanning the QR (key in the address), sends its name and waits for Allow on the PC.
if (v === 'pair-confirm') {
  history.replaceState(null, '', '/m/pair?t=themes-demo');
  clickWhenReady((b) => b.getAttribute('type') === 'submit');
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
