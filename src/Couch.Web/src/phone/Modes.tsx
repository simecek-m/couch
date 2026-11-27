import { useState } from 'react';
import { api } from '../shared/api';
import { DeviceChip, deviceRows } from '../shared/devices';
import { AUDIO_LABELS, DISPLAY_LABELS, MODE_IDS, MODE_NAMES, STEAM_LABELS, STEP_LABELS, type ModeId, type PhoneState } from '../shared/types';
import { Icon, Spinner } from '../shared/ui';
import type { Route } from './router';
import { PhoneHeader } from './chrome';

/** Domovská obrazovka telefonu: přepínač presetů, aktuální nastavení PC a připojená zařízení s baterií. */
export function Modes(props: { state: PhoneState; navigate: (r: Route) => void; offline: boolean }) {
  const { state, navigate, offline } = props;
  const [error, setError] = useState<string | null>(null);

  const activate = async (id: ModeId) => {
    if (state.activating || id === state.activeMode) return;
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
  const steam = cur
    ? state.steam.bigPicture
      ? 'Big Picture'
      : state.steam.running
        ? cur.steam === 'keep'
          ? 'Běží'
          : STEAM_LABELS[cur.steam]
        : 'Neběží'
    : '';

  return (
    <div className="phone">
      <div className="phone-content" style={{ gap: 20, padding: '32px 16px calc(20px + env(safe-area-inset-bottom))' }}>
        <PhoneHeader host={state.host} offline={offline} navigate={navigate} />

        <div className="now-hero">
          <span className="section-label">{active ? 'Teď běží' : 'Vyber preset'}</span>
          <div role="group" aria-label="Presety" className="preset-list">
            {MODE_IDS.map((id) => {
              const on = id === active;
              const busy = state.activating && state.activatingMode === id;
              return (
                <button key={id} type="button" className="pixel" aria-pressed={on} onClick={() => activate(id)} disabled={state.activating}>
                  <span className="prompt" aria-hidden="true">
                    &gt;
                  </span>
                  {MODE_NAMES[id]}
                  {busy && <Spinner label="Přepínám" style={{ marginLeft: 12 }} />}
                </button>
              );
            })}
          </div>
        </div>

        {error && (
          <div className="notice error" role="alert">
            <strong>{error}</strong>
          </div>
        )}
        {failures.length > 0 && !state.activating && (
          <div className="notice error" role="status">
            <strong>Preset se nepřepnul celý</strong>
            {failures.map((f) => (
              <span key={f.step}>
                {STEP_LABELS[f.step]}: {f.message}
              </span>
            ))}
          </div>
        )}

        <section aria-label="Aktuální nastavení" className="now-card">
          {cur ? (
            (
              [
                ['Obraz', DISPLAY_LABELS[cur.display], <Icon.Screen key="i" />],
                ['Zvuk', AUDIO_LABELS[cur.audio], <Icon.Headphones key="i" />],
                ['Steam', steam, <Icon.Apps key="i" />],
              ] as const
            ).map(([label, value, icon]) => (
              <div key={label} className="now-item">
                <span className="now-item-icon">{icon}</span>
                <span className="now-item-label">{label}</span>
                <span className="now-item-value">{value}</span>
              </div>
            ))
          ) : (
            <span className="muted now-empty">Vyber preset nahoře.</span>
          )}
        </section>

        <div style={{ flex: 1 }} />

        <div className="device-list">
          <span className="section-label">Připojení</span>
          {deviceRows(state).map((row) => (
            <DeviceChip key={row.key} row={row} />
          ))}
        </div>
      </div>
    </div>
  );
}
