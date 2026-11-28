import { useEffect, useRef, useState } from 'react';
import { api } from '../shared/api';
import type { PhoneState } from '../shared/types';
import { useT } from '../shared/i18n';
import { Icon } from '../shared/ui';
import { BackHeader } from './chrome';
import { hrefOf, type Route } from './router';

export function Control(props: { state: PhoneState; navigate: (r: Route) => void; offline: boolean }) {
  const { state, navigate, offline } = props;
  const t = useT();
  const [level, setLevel] = useState(state.volume.level);
  const [muted, setMuted] = useState(state.volume.muted);
  const lastLocal = useRef(0);
  const pending = useRef<number | null>(null);
  const sendTimer = useRef<number | undefined>(undefined);

  // Adopt the server value only when nobody is moving the slider (a change from the PC or the keyboard).
  useEffect(() => {
    if (Date.now() - lastLocal.current > 800) {
      setLevel(state.volume.level);
      setMuted(state.volume.muted);
    }
  }, [state.volume.level, state.volume.muted]);

  const sendLevel = (v: number) => {
    pending.current = v;
    if (sendTimer.current !== undefined) return;
    // Send at most every 60 ms; the last value is always sent.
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
      <span className="icon-tile">{icon}</span>
      <span style={{ flex: 1, display: 'flex', flexDirection: 'column', gap: 2 }}>
        <span className="nav-card-title">{title}</span>
        <span className="muted" style={{ fontSize: 13 }}>
          {desc}
        </span>
      </span>
      <span style={{ color: 'var(--muted)', display: 'flex' }}>
        <Icon.ChevronRight />
      </span>
    </a>
  );

  return (
    <div className="phone sub-screen" style={{ gap: 12 }}>
      <BackHeader title={t.control} back="modes" backLabel={t.backToPresets} onBack={() => navigate('modes')} offline={offline} />
      <div className="phone-content" style={{ gap: 12 }}>
        <div className="volume-card">
          <div style={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between' }}>
            <span className="volume-title">{t.volume}</span>
            <span className="volume-value" style={{ color: muted ? 'var(--muted)' : 'var(--text)' }}>
              {muted ? t.muted : t.percent(level)}
            </span>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
            <button type="button" className="mute-btn" aria-label={muted ? t.unmute : t.mute} aria-pressed={muted} onClick={toggleMute}>
              <Icon.Speaker muted={muted} />
            </button>
            <label htmlFor="vol" className="sr-only">
              {t.volume}
            </label>
            <input id="vol" type="range" min={0} max={100} value={level} onChange={(e) => onSlide(Number(e.target.value))} className="range" />
          </div>
        </div>

        {link('mouse', t.mouse, t.mouseDesc, <Icon.Mouse />)}
        {link('keyboard', t.keyboard, t.keyboardDesc, <Icon.Keyboard />)}
      </div>
    </div>
  );
}
