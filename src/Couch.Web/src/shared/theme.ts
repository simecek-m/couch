import { useEffect } from 'react';
import type { Appearance, ThemeColor, ThemeMode } from './types';

const STORE_KEY = 'couch.appearance';
const MODES: ThemeMode[] = ['dark', 'light', 'system'];
const COLORS: ThemeColor[] = ['orange', 'yellow', 'green', 'teal', 'blue', 'violet', 'pink', 'coral'];

/** Nastaví režim a barvu na <html> (styles.css podle nich přepne proměnné) a zapamatuje si je. */
export function applyAppearance(a: Appearance) {
  const root = document.documentElement;
  root.dataset.mode = a.mode;
  root.dataset.color = a.color;
  syncThemeColor();
  try {
    localStorage.setItem(STORE_KEY, JSON.stringify(a));
  } catch {
    /* soukromý režim */
  }
}

/** Před prvním stavem ze serveru použít poslední známý vzhled, ať obrazovka nepřebliká. */
export function restoreAppearance() {
  let saved: Partial<Appearance> | null = null;
  try {
    saved = JSON.parse(localStorage.getItem(STORE_KEY) ?? 'null');
  } catch {
    /* bez úložiště nebo poškozená hodnota */
  }
  const root = document.documentElement;
  root.dataset.mode = saved?.mode && MODES.includes(saved.mode) ? saved.mode : 'dark';
  root.dataset.color = saved?.color && COLORS.includes(saved.color) ? saved.color : 'orange';
  syncThemeColor();
  // Režim „Systém": při přepnutí systému změnit i barvu lišty prohlížeče v telefonu.
  window.matchMedia?.('(prefers-color-scheme: light)').addEventListener?.('change', syncThemeColor);
}

/** Barva lišty prohlížeče / stavového řádku v telefonu podle aktuálního pozadí. */
function syncThemeColor() {
  const meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
  if (!meta) return;
  const bg = getComputedStyle(document.documentElement).getPropertyValue('--bg').trim();
  if (bg) meta.content = bg;
}

/** Použije vzhled ze stavu serveru, kdykoli se změní. */
export function useAppearance(a: Appearance | undefined) {
  const mode = a?.mode;
  const color = a?.color;
  useEffect(() => {
    if (mode && color) applyAppearance({ mode, color });
  }, [mode, color]);
}
