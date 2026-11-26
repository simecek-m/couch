import { useState } from 'react';
import { api } from '../shared/api';
import { AUDIO_LABELS, DISPLAY_LABELS, MODE_IDS, MODE_NAMES, STEAM_LABELS, STEP_LABELS, type ModeId, type PhoneState } from '../shared/types';
import type { Route } from './router';
import { PhoneHeader, TabBar } from './chrome';

export function Modes(props: { state: PhoneState; navigate: (r: Route) => void; offline: boolean }) {
  const { state, navigate, offline } = props;
  const [error, setError] = useState<string | null>(null);

  const activate = async (id: ModeId) => {
    if (state.activating) return;
    setError(null);
    try {
      await api('POST', `/api/modes/${id}/activate`);
    } catch (e) {
      setError(`Přepnutí selhalo: ${(e as Error).message}`);
    }
  };

  const active = state.activeMode;
  const cur = active ? state.modes[active] : null;
  const failures = state.lastResult && state.lastResult.mode === active ? state.lastResult.steps.filter((s) => s.status === 'failed') : [];

  return (
    <div className="phone with-tabs">
      <div className="phone-content" style={{ gap: 20, padding: '28px 20px 16px' }}>
        <PhoneHeader host={state.host} offline={offline} />

        <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
          <span className="section-label">Módy</span>
          {MODE_IDS.map((id) => {
            const on = id === active;
            const busy = state.activating && state.activatingMode === id;
            const m = state.modes[id];
            return (
              <button key={id} type="button" className={`mode-card${on ? ' on' : ''}`} aria-pressed={on} onClick={() => activate(id)} disabled={state.activating}>
                <span style={{ display: 'flex', flexDirection: 'column', gap: 4, textAlign: 'left' }}>
                  <span className="display mode-card-name">{MODE_NAMES[id]}</span>
                  <span className="mode-card-desc">
                    {DISPLAY_LABELS[m.display]} · {AUDIO_LABELS[m.audio].toLowerCase()} · {m.steam === 'keep' ? 'Steam beze změny' : m.steam === 'window' ? 'Steam v okně' : 'Big Picture'}
                  </span>
                </span>
                <span className="mode-card-tag">
                  {busy ? <span className="spinner" style={{ width: 14, height: 14 }} /> : on ? 'Aktivní' : 'Zapnout'}
                </span>
              </button>
            );
          })}
        </div>

        {error && (
          <div className="notice error" role="alert">
            <strong>{error}</strong>
          </div>
        )}
        {failures.length > 0 && !state.activating && (
          <div className="notice error" role="status">
            <strong>Mód se nepřepnul celý</strong>
            {failures.map((f) => (
              <span key={f.step}>
                {STEP_LABELS[f.step]}: {f.message}
              </span>
            ))}
          </div>
        )}

        {cur && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
            <span className="section-label" style={{ marginBottom: 4 }}>
              Teď na PC
            </span>
            {[
              ['Obraz', DISPLAY_LABELS[cur.display]],
              ['Zvuk', AUDIO_LABELS[cur.audio]],
              ['Steam', state.steam.bigPicture ? 'Big Picture' : state.steam.running ? (cur.steam === 'keep' ? 'Běží' : STEAM_LABELS[cur.steam]) : 'Neběží'],
            ].map(([label, value]) => (
              <div key={label} className="now-row">
                <span className="muted">{label}</span>
                <span style={{ fontWeight: 600 }}>{value}</span>
              </div>
            ))}
          </div>
        )}
      </div>
      <TabBar current="modes" navigate={navigate} />
    </div>
  );
}
