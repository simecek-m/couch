import { useEffect, useRef, useState } from 'react';
import { api } from '../shared/api';
import type { AudioTarget, PhoneState } from '../shared/types';
import { useT } from '../shared/i18n';
import { Icon, PX } from '../shared/ui';
import { BackHeader } from './chrome';
import { hrefOf, type Route } from './router';

const OUTPUTS: { id: AudioTarget; icon: string }[] = [
  { id: 'headphones', icon: PX.headset },
  { id: 'tv', icon: PX.display },
];

export function Control(props: { state: PhoneState; navigate: (r: Route) => void; offline: boolean }) {
  const { state, navigate, offline } = props;
  const t = useT();
  const [level, setLevel] = useState(state.volume.level);
  const [muted, setMuted] = useState(state.volume.muted);
  const [output, setOutput] = useState(state.audio.output);
  const [outputError, setOutputError] = useState<string | null>(null);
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

  useEffect(() => setOutput(state.audio.output), [state.audio.output]);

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

  const pickOutput = async (target: AudioTarget) => {
    if (target === output) return;
    setOutput(target);
    setOutputError(null);
    try {
      await api('PUT', '/api/audio/output', { target });
    } catch (e) {
      setOutput(state.audio.output);
      setOutputError((e as Error).message);
    }
  };

  const available = (id: AudioTarget) => (id === 'tv' ? state.audio.tv : state.audio.headphones);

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
        <section className="sound-card" aria-labelledby="sound-title">
          <div className="sound-head">
            <span className="icon-tile">
              <Icon.Headphones />
            </span>
            <span style={{ flex: 1, display: 'flex', flexDirection: 'column', gap: 2 }}>
              <h2 id="sound-title" className="nav-card-title">
                {t.sound}
              </h2>
              <span className="muted" style={{ fontSize: 13 }}>
                {t.soundDesc}
              </span>
            </span>
          </div>

          <div className="sound-part">
            <span className="sound-part-text">
              <span id="audio-device-label" className="sound-part-title">
                {t.audioDevice}
              </span>
              <span className="sound-part-desc">{t.audioDeviceDesc}</span>
            </span>
            <div role="radiogroup" aria-labelledby="audio-device-label" className="seg-grid output-seg">
              {OUTPUTS.map((o) => (
                <button
                  key={o.id}
                  type="button"
                  role="radio"
                  aria-checked={output === o.id}
                  disabled={!available(o.id)}
                  onClick={() => pickOutput(o.id)}
                >
                  <Icon.Key d={o.icon} />
                  {o.id === 'tv' ? t.tv : t.headphones}
                </button>
              ))}
            </div>
            {!state.audio.tv && <span className="sound-part-desc">{t.tvAudioUnavailable}</span>}
            {outputError && (
              <div className="notice error" role="alert">
                <strong>{outputError}</strong>
              </div>
            )}
          </div>

          <div className="sound-part">
            <span style={{ display: 'flex', alignItems: 'flex-end', justifyContent: 'space-between', gap: 12 }}>
              <span className="sound-part-text">
                <label htmlFor="vol" className="sound-part-title">
                  {t.volume}
                </label>
                <span className="sound-part-desc">{t.volumeDesc}</span>
              </span>
              <span className="volume-value" style={{ color: muted ? 'var(--muted)' : 'var(--text)' }}>
                {muted ? t.muted : t.percent(level)}
              </span>
            </span>
            <input id="vol" type="range" min={0} max={100} value={level} onChange={(e) => onSlide(Number(e.target.value))} className="range" />
          </div>
        </section>

        {link('mouse', t.mouse, t.mouseDesc, <Icon.Mouse />)}
        {link('keyboard', t.keyboard, t.keyboardDesc, <Icon.Keyboard />)}
      </div>
    </div>
  );
}
