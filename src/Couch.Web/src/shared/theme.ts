import { useEffect } from 'react';
import type { Appearance, ThemeColor, ThemeMode } from './types';

const STORE_KEY = 'couch.appearance';
const MODES: ThemeMode[] = ['dark', 'light', 'system'];
const COLORS: ThemeColor[] = ['pink', 'orange', 'yellow', 'green', 'teal', 'blue', 'violet', 'coral'];

/** Sets the mode and color on <html> (styles.css switches the variables by them) and remembers them. */
export function applyAppearance(a: Appearance) {
  const root = document.documentElement;
  root.dataset.mode = a.mode;
  root.dataset.color = a.color;
  syncThemeColor();
  try {
    localStorage.setItem(STORE_KEY, JSON.stringify(a));
  } catch {
    /* private mode */
  }
}

/** Before the first state from the server, use the last known look so the screen doesn't flash. */
export function restoreAppearance() {
  let saved: Partial<Appearance> | null = null;
  try {
    saved = JSON.parse(localStorage.getItem(STORE_KEY) ?? 'null');
  } catch {
    /* no storage or a corrupted value */
  }
  const root = document.documentElement;
  root.dataset.mode = saved?.mode && MODES.includes(saved.mode) ? saved.mode : 'dark';
  root.dataset.color = saved?.color && COLORS.includes(saved.color) ? saved.color : 'pink';
  syncThemeColor();
  // "System" mode: when the system switches, also change the browser bar color on the phone.
  window.matchMedia?.('(prefers-color-scheme: light)').addEventListener?.('change', syncThemeColor);
}

/** Color of the browser bar / status bar on the phone, from the current background. */
function syncThemeColor() {
  const meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
  if (!meta) return;
  const bg = getComputedStyle(document.documentElement).getPropertyValue('--bg').trim();
  if (bg) meta.content = bg;
}

/** Applies the look from the server state whenever it changes. */
export function useAppearance(a: Appearance | undefined) {
  const mode = a?.mode;
  const color = a?.color;
  useEffect(() => {
    if (mode && color) applyAppearance({ mode, color });
  }, [mode, color]);
}
