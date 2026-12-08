import { StrictMode, useEffect, useMemo, useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { contrast, DEFAULTS, DERIVED, derive, GROUPS, PRESETS } from './theme';
import './playground.css';

const STORE_KEY = 'couch.themes.v3';

interface Saved {
  values: Record<string, string>;
  auto: Record<string, boolean>;
}

function load(): Saved {
  const fresh: Saved = { values: { ...DEFAULTS }, auto: Object.fromEntries(DERIVED.map((k) => [k, true])) };
  try {
    const s = JSON.parse(localStorage.getItem(STORE_KEY) ?? 'null') as Saved | null;
    if (s) return { values: { ...fresh.values, ...s.values }, auto: { ...fresh.auto, ...s.auto } };
  } catch {
    /* no storage */
  }
  return fresh;
}

interface Frame {
  kind: 'desktop' | 'phone';
  view: string;
  mode?: 'light';
  label: string;
}

const FRAMES: Frame[] = [
  { kind: 'desktop', view: '', label: 'PC – presets' },
  { kind: 'desktop', view: 'settings', label: 'PC – settings' },
  { kind: 'desktop', view: 'controller', label: 'PC – settings, controller' },
  { kind: 'desktop', view: 'devices', label: 'PC – settings, devices' },
  { kind: 'desktop', view: 'phone', label: 'PC – settings, phone' },
  { kind: 'desktop', view: 'plugins', label: 'PC – settings, plugins' },
  { kind: 'desktop', view: 'about', label: 'PC – about' },
  { kind: 'desktop', view: 'pair', label: 'PC – pairing' },
  { kind: 'desktop', view: 'failed', label: 'PC – errors' },
  { kind: 'desktop', view: 'busy', label: 'PC – switching' },
  { kind: 'desktop', view: 'appearance', label: 'PC – appearance' },
  { kind: 'desktop', view: '', mode: 'light', label: 'PC – light' },
  { kind: 'desktop', view: 'appearance', mode: 'light', label: 'PC – appearance, light' },
  { kind: 'phone', view: '', label: 'Phone – presets' },
  { kind: 'phone', view: 'control', label: 'Phone – control' },
  { kind: 'phone', view: 'mouse', label: 'Phone – mouse' },
  { kind: 'phone', view: 'keyboard', label: 'Phone – keyboard' },
  { kind: 'phone', view: 'pair', label: 'Phone – pairing' },
  { kind: 'phone', view: 'pair-confirm', label: 'Phone – pairing confirmation' },
  { kind: 'phone', view: 'unpaired', label: 'Phone – unpaired' },
  { kind: 'phone', view: 'failed', label: 'Phone – errors' },
  { kind: 'phone', view: 'busy', label: 'Phone – switching' },
  { kind: 'phone', view: '', mode: 'light', label: 'Phone – light' },
  { kind: 'phone', view: 'control', mode: 'light', label: 'Phone – control, light' },
];

const frameQuery = (f: Frame) => {
  const q = new URLSearchParams();
  if (f.view) q.set('view', f.view);
  if (f.mode) q.set('mode', f.mode);
  const s = q.toString();
  return s ? `?${s}` : '';
};

const SIZE = { desktop: { w: 1100, h: 720 }, phone: { w: 390, h: 844 } };

function Playground() {
  const [saved, setSaved] = useState<Saved>(load);
  const [zoom, setZoom] = useState(0.55);
  const [copied, setCopied] = useState(false);
  const frames = useRef<(HTMLIFrameElement | null)[]>([]);

  // Resulting values: with "auto" on, derived tokens are computed from the accent.
  const values = useMemo(() => {
    // For the default accent, the exact values from styles.css, so the export doesn't show tiny rounding differences.
    const d = saved.values.accent === DEFAULTS.accent ? DEFAULTS : derive(saved.values.accent);
    const v = { ...saved.values };
    for (const k of DERIVED) if (saved.auto[k]) v[k] = d[k];
    return v;
  }, [saved]);

  const applyTo = (f: HTMLIFrameElement | null) => {
    const root = f?.contentDocument?.documentElement;
    if (!root) return;
    // Only changed values, so light mode and the colors from the settings still show in the previews.
    for (const [k, v] of Object.entries(values)) {
      if (v !== DEFAULTS[k]) root.style.setProperty(`--${k}`, v);
      else root.style.removeProperty(`--${k}`);
    }
  };

  useEffect(() => {
    frames.current.forEach(applyTo);
    try {
      localStorage.setItem(STORE_KEY, JSON.stringify(saved));
    } catch {
      /* no storage */
    }
  });

  const set = (k: string, v: string) =>
    setSaved((s) => ({ values: { ...s.values, [k]: v }, auto: k in s.auto ? { ...s.auto, [k]: false } : s.auto }));
  const setAccent = (accent: string) => setSaved((s) => ({ ...s, values: { ...s.values, accent } }));
  const toggleAuto = (k: string) => setSaved((s) => ({ ...s, auto: { ...s.auto, [k]: !s.auto[k] } }));
  const reset = () => setSaved({ values: { ...DEFAULTS }, auto: Object.fromEntries(DERIVED.map((k) => [k, true])) });

  const changed = Object.keys(DEFAULTS).filter((k) => values[k] !== DEFAULTS[k]);
  const css = changed.length ? `:root {\n${changed.map((k) => `  --${k}: ${values[k]};`).join('\n')}\n}` : '/* no changes from styles.css */';

  const copy = async () => {
    await navigator.clipboard.writeText(css);
    setCopied(true);
    window.setTimeout(() => setCopied(false), 1200);
  };

  const checks = [
    { label: 'Button text', a: values['on-accent'], b: values.accent, min: 4.5 },
    { label: 'Accent on background', a: values.accent, b: values.bg, min: 3 },
    { label: 'Accent on card', a: values.accent, b: values.card, min: 3 },
    { label: 'Text on background', a: values.text, b: values.bg, min: 4.5 },
    { label: 'Muted text', a: values.muted, b: values.card, min: 4.5 },
  ];

  return (
    <div className="pg">
      <aside className="pg-panel">
        <h1>Couch · vzhled</h1>

        <section>
          <h2>Akcent</h2>
          <div className="pg-accent">
            <input type="color" value={values.accent} onChange={(e) => setAccent(e.target.value)} aria-label="Accent color" />
            <input
              className="pg-hex"
              value={saved.values.accent}
              onChange={(e) => /^#[0-9a-f]{6}$/i.test(e.target.value) && setAccent(e.target.value.toLowerCase())}
              aria-label="Accent hex"
              spellCheck={false}
            />
          </div>
          <div className="pg-presets">
            {PRESETS.map((p) => (
              <button
                key={p.accent}
                type="button"
                title={p.name}
                aria-label={p.name}
                aria-pressed={values.accent === p.accent}
                style={{ background: p.accent }}
                onClick={() => setAccent(p.accent)}
              />
            ))}
          </div>
        </section>

        <section>
          <h2>Kontrast</h2>
          <ul className="pg-checks">
            {checks.map((c) => {
              const r = contrast(c.a, c.b);
              return (
                <li key={c.label} className={r >= c.min ? 'ok' : 'bad'}>
                  <span className="pg-sample" style={{ color: c.a, background: c.b }}>
                    Aa
                  </span>
                  <span>{c.label}</span>
                  <b>{r.toFixed(1)}</b>
                  <small>min {c.min}</small>
                </li>
              );
            })}
          </ul>
        </section>

        {GROUPS.map((g) => (
          <section key={g.label}>
            <h2>{g.label}</h2>
            {g.keys.map((k) => (
              <label key={k} className={`pg-token${values[k] !== DEFAULTS[k] ? ' changed' : ''}`}>
                <input type="color" value={values[k]} onChange={(e) => set(k, e.target.value)} />
                <span className="pg-name">--{k}</span>
                <code>{values[k]}</code>
                {k in saved.auto && (
                  <button type="button" className="pg-auto" aria-pressed={saved.auto[k]} onClick={() => toggleAuto(k)} title="Derive from accent">
                    auto
                  </button>
                )}
                {values[k] !== DEFAULTS[k] && !saved.auto[k] && (
                  <button type="button" className="pg-undo" title={`Reset to ${DEFAULTS[k]}`} onClick={() => set(k, DEFAULTS[k])}>
                    ↺
                  </button>
                )}
              </label>
            ))}
          </section>
        ))}

        <section>
          <h2>Export</h2>
          <pre className="pg-css">{css}</pre>
          <div className="pg-row">
            <button type="button" onClick={copy}>
              {copied ? 'Copied' : 'Copy CSS'}
            </button>
            <button type="button" onClick={reset}>
              Reset all
            </button>
          </div>
        </section>
      </aside>

      <main className="pg-stage">
        <div className="pg-toolbar">
          <label>
            Zoom {Math.round(zoom * 100)} %
            <input type="range" min={0.3} max={1} step={0.05} value={zoom} onChange={(e) => setZoom(+e.target.value)} />
          </label>
        </div>
        {(['desktop', 'phone'] as const).map((kind) => (
          <div key={kind} className="pg-grid">
            {FRAMES.map((f, i) =>
              f.kind !== kind ? null : (
                <figure key={i} style={{ width: SIZE[kind].w * zoom }}>
                  <figcaption>
                    {f.label}
                    <a href={`/${kind}.html${frameQuery(f)}`} target="_blank" rel="noreferrer">
                      open
                    </a>
                  </figcaption>
                  <div className="pg-frame" style={{ width: SIZE[kind].w * zoom, height: SIZE[kind].h * zoom }}>
                    <iframe
                      ref={(el) => {
                        frames.current[i] = el;
                      }}
                      title={f.label}
                      src={`/${kind}.html${frameQuery(f)}`}
                      width={SIZE[kind].w}
                      height={SIZE[kind].h}
                      style={{ transform: `scale(${zoom})` }}
                      onLoad={(e) => applyTo(e.currentTarget)}
                    />
                  </div>
                </figure>
              ),
            )}
          </div>
        ))}
      </main>
    </div>
  );
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <Playground />
  </StrictMode>,
);
