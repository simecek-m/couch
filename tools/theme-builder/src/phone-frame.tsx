import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { clickWhenReady, installMock, view } from './mock';
import '@couch/shared/ui';
import '@couch/phone/phone.css';
import { App } from '@couch/phone/App';

// Párování a „nespárováno" ukazuje telefon jen bez tokenu (spárovaný telefon z /m/pair přesměruje na presety).
const v = view();
installMock({ paired: v !== 'pair' && v !== 'pair-confirm' && v !== 'unpaired' });

// Telefon směruje podle cesty; pro náhled nastavíme cestu ještě před prvním vykreslením.
if (['control', 'mouse', 'keyboard', 'pair'].includes(v)) history.replaceState(null, '', `/m/${v}`);
// Potvrzení párování: telefon jako po naskenování QR (klíč v adrese) odešle jméno a čeká na Povolit na PC.
if (v === 'pair-confirm') {
  history.replaceState(null, '', '/m/pair?t=themes-demo');
  clickWhenReady((b) => b.getAttribute('type') === 'submit');
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
