import { useEffect, useRef, useState } from 'react';
import { api } from '../shared/api';
import type { PhoneState } from '../shared/types';
import { Icon } from '../shared/ui';
import { PhoneHeader, TabBar } from './chrome';
import { hrefOf, type Route } from './router';

export function Control(props: { state: PhoneState; navigate: (r: Route) => void; offline: boolean }) {
  const { state, navigate, offline } = props;
  const [level, setLevel] = useState(state.volume.level);
  const [muted, setMuted] = useState(state.volume.muted);
  const lastLocal = useRef(0);
  const pending = useRef<number | null>(null);
  const sendTimer = useRef<number | undefined>(undefined);

  // Hodnotu ze serveru převzít, jen když s posuvníkem zrovna nikdo nehýbe (změna z PC nebo klávesnice).
  useEffect(() => {
    if (Date.now() - lastLocal.current > 800) {
      setLevel(state.volume.level);
      setMuted(state.volume.muted);
    }
  }, [state.volume.level, state.volume.muted]);

  const sendLevel = (v: number) => {
    pending.current = v;
    if (sendTimer.current !== undefined) return;
    // Posílat nejvýš po 60 ms, poslední hodnota se pošle vždy.
    sendTimer.current = window.setTimeout(async function flush() {
      const value = pending.current;
      pending.current = null;
      if (value !== null) await api('PUT', '/api/volume', { level: value }).catch(() => {});
      if (pending.current !== null) sendTimer.current = window.setTimeout(flush, 60);
      else sendTimer.current = undefined;
    }, 60);
  };

  const onSlide = (v: number) => {
    lastLocal.current = Date.now();
    setLevel(v);
    setMuted(false);
    sendLevel(v);
  };

  const toggleMute = () => {
    lastLocal.current = Date.now();
    const next = !muted;
    setMuted(next);
    api('PUT', '/api/volume', { muted: next }).catch(() => {});
  };

  const link = (r: Route, title: string, desc: string, icon: React.ReactNode) => (
    <a
      href={hrefOf(r)}
      className="nav-card"
      onClick={(e) => {
        e.preventDefault();
        navigate(r);
      }}
    >
      <span className="icon-tile raised">{icon}</span>
      <span style={{ flex: 1, display: 'flex', flexDirection: 'column', gap: 2 }}>
        <span className="display" style={{ fontSize: 22, letterSpacing: '-0.02em' }}>
          {title}
        </span>
        <span className="muted" style={{ fontSize: 13 }}>
          {desc}
        </span>
      </span>
      <span style={{ color: 'var(--faint)', display: 'flex' }}>
        <Icon.ChevronRight />
      </span>
    </a>
  );

  return (
    <div className="phone with-tabs">
      <div className="phone-content" style={{ gap: 14, padding: '28px 16px 16px' }}>
        <PhoneHeader host={state.host} offline={offline} />

        <div className="volume-card">
          <div style={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between' }}>
            <span className="display" style={{ fontSize: 22, letterSpacing: '-0.02em' }}>
              Hlasitost
            </span>
            <span className="display" style={{ fontSize: 22, fontVariantNumeric: 'tabular-nums', color: muted ? 'var(--faint)' : 'var(--text)' }}>
              {muted ? 'Ztlumeno' : `${level} %`}
            </span>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
            <button type="button" className="mute-btn" aria-label={muted ? 'Zapnout zvuk' : 'Ztlumit'} aria-pressed={muted} onClick={toggleMute}>
              <Icon.Speaker muted={muted} />
            </button>
            <label htmlFor="vol" className="sr-only">
              Hlasitost
            </label>
            <input id="vol" type="range" min={0} max={100} value={level} onChange={(e) => onSlide(Number(e.target.value))} className="range" />
          </div>
        </div>

        {link('mouse', 'Myš', 'Touchpad přes celý displej', <Icon.Mouse />)}
        {link('keyboard', 'Klávesnice', 'Psaní a zkratky', <Icon.Keyboard />)}
      </div>
      <TabBar current="control" navigate={navigate} />
    </div>
  );
}
