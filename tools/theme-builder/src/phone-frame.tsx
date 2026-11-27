import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { installMock, view } from './mock';
import '@couch/shared/ui';
import '@couch/phone/phone.css';
import { App } from '@couch/phone/App';

// Párování a „nespárováno" ukazuje telefon jen bez tokenu (spárovaný telefon z /m/pair přesměruje na presety).
const v = view();
installMock({ paired: v !== 'pair' && v !== 'unpaired' });

// Telefon směruje podle cesty; pro náhled nastavíme cestu ještě před prvním vykreslením.
if (['control', 'mouse', 'keyboard', 'pair'].includes(v)) history.replaceState(null, '', `/m/${v}`);

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
