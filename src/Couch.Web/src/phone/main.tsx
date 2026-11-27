import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '../shared/ui';
import { restoreAppearance } from '../shared/theme';
import './phone.css';
import { App } from './App';

restoreAppearance();

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
