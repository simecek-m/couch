import stylesCss from '@couch/shared/styles.css?raw';

/** Color variables from :root in styles.css – loaded straight from the source so they never drift from the app. */
export const DEFAULTS: Record<string, string> = (() => {
  // Dark defaults: the :root blocks without data-mode (neutral colors, orange, accent mapping); var() gets substituted.
  const decls: Record<string, string> = {};
  const css = stylesCss.replace(/\/\*[\s\S]*?\*\//g, '');
  for (const m of css.matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
    const selectors = m[1].split(',').map((s) => s.trim());
    if (!selectors.includes(':root') || m[1].includes('data-mode')) continue;
    for (const d of m[2].matchAll(/--([\w-]+)\s*:\s*([^;]+);/g)) decls[d[1]] = d[2].trim();
  }
  const resolve = (v: string, depth = 0): string => {
    const ref = v.match(/^var\(--([\w-]+)\)$/);
    return ref && depth < 5 ? resolve(decls[ref[1]] ?? '', depth + 1) : v;
  };
  const out: Record<string, string> = {};
  for (const [k, v] of Object.entries(decls)) {
    const r = resolve(v);
    if (/^#[0-9a-fA-F]{3,8}$/.test(r)) out[k] = r.toLowerCase();
  }
  return out;
})();

export const GROUPS: { label: string; keys: string[] }[] = [
  { label: 'Accent', keys: ['accent', 'on-accent', 'accent-shadow'] },
  { label: 'States', keys: ['ok', 'error'] },
  { label: 'Surfaces', keys: ['bg', 'panel', 'card', 'raised', 'raised-2', 'deep'] },
  { label: 'Lines', keys: ['line', 'line-2', 'line-strong', 'track'] },
  { label: 'Text', keys: ['text', 'text-2', 'text-3', 'muted', 'faint', 'ghost'] },
];

/** Tokens that can be derived from the accent. */
export const DERIVED = ['on-accent', 'accent-shadow'] as const;

type Rgb = [number, number, number];

export function hexToRgb(hex: string): Rgb {
  let h = hex.replace('#', '');
  if (h.length === 3) h = [...h].map((c) => c + c).join('');
  return [0, 2, 4].map((i) => parseInt(h.slice(i, i + 2), 16)) as Rgb;
}

export function rgbToHex([r, g, b]: Rgb) {
  return '#' + [r, g, b].map((v) => Math.round(Math.max(0, Math.min(255, v))).toString(16).padStart(2, '0')).join('');
}

const mix = (a: Rgb, b: Rgb, t: number): Rgb => [0, 1, 2].map((i) => a[i] + (b[i] - a[i]) * t) as Rgb;

function luminance(hex: string) {
  const [r, g, b] = hexToRgb(hex).map((v) => {
    const c = v / 255;
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

export function contrast(a: string, b: string) {
  const [x, y] = [luminance(a), luminance(b)].sort((p, q) => q - p);
  return (x + 0.05) / (y + 0.05);
}

/**
 * Derived from the default look: shadow ≈ 32 % of the accent's lightness (#e85cc6 → #4a1742),
 * text on the accent ≈ 11 % (#1a0416); for a dark accent, near-white with a tint of the accent instead.
 */
export function derive(accent: string): Record<(typeof DERIVED)[number], string> {
  const a = hexToRgb(accent);
  const black: Rgb = [0, 0, 0];
  const dark = rgbToHex(mix(black, a, 0.11));
  const light = rgbToHex(mix([255, 255, 255], a, 0.06));
  return {
    'accent-shadow': rgbToHex(mix(black, a, 0.32)),
    'on-accent': contrast(dark, accent) >= contrast(light, accent) ? dark : light,
  };
}

export const PRESETS: { name: string; accent: string }[] = [
  { name: 'Pink', accent: '#e85cc6' },
  { name: 'Purple', accent: '#9b7bff' },
  { name: 'Blue', accent: '#4d9fff' },
  { name: 'Teal', accent: '#2ed3c6' },
  { name: 'Lime', accent: '#a6e22e' },
  { name: 'Yellow', accent: '#ffcc33' },
  { name: 'Orange', accent: '#ff8a3d' },
  { name: 'Red', accent: '#ff4d6a' },
];
