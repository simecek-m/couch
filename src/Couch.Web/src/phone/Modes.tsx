import { useState, type CSSProperties } from 'react';
import { api } from '../shared/api';
import { DeviceChip, deviceRows } from '../shared/devices';
import { useT } from '../shared/i18n';
import { MODE_IDS, type ModeId, type PhoneState } from '../shared/types';
import { Icon, Spinner } from '../shared/ui';
import type { Route } from './router';
import { PhoneHeader } from './chrome';

/** Domovská obrazovka telefonu: přepínač presetů, aktuální nastavení PC a připojená zařízení s baterií. */
export function Modes(props: { state: PhoneState; navigate: (r: Route) => void; offline: boolean }) {
  const { state, navigate, offline } = props;
  const t = useT();
  const [error, setError] = useState<string | null>(null);

  const activate = async (id: ModeId) => {
    if (state.activating || id === state.activeMode) return;
    setError(null);
    try {
      await api('POST', `/api/modes/${id}/activate`);
    } catch (e) {
      setError(t.switchFailed((e as Error).message));
    }
  };

  const active = state.activeMode;
  const cur = active ? state.modes[active] : null;
  const failures = state.lastResult && state.lastResult.mode === active ? state.lastResult.steps.filter((s) => s.status === 'failed') : [];
  const steam = cur
    ? state.steam.bigPicture
      ? 'Big Picture'
      : state.steam.running
        ? cur.steam === 'keep' || cur.steam === 'close'
          ? t.steamRunning
          : t.steamActions[cur.steam]
        : t.steamNotRunning
    : '';

  return (
    <div className="phone">
      <div className="phone-content" style={{ gap: 20, padding: '32px 16px calc(20px + env(safe-area-inset-bottom))' }}>
        <PhoneHeader host={state.host} offline={offline} navigate={navigate} />

        <div className="now-hero">
          <span className="section-label">{active ? t.nowRunning : t.choosePreset}</span>
          <div
            role="group"
            aria-label={t.presets}
            className="preset-list"
            style={{ '--preset-chars': Math.max(...MODE_IDS.map((id) => t.modeNames[id].length)) + 1.3 } as CSSProperties}
          >
            {MODE_IDS.map((id) => {
              const on = id === active;
              const busy = state.activating && state.activatingMode === id;
              return (
                <button key={id} type="button" className="pixel" aria-pressed={on} onClick={() => activate(id)} disabled={state.activating}>
                  <span className="prompt" aria-hidden="true">
                    &gt;
                  </span>
                  {t.modeNames[id]}
                  {busy && <Spinner label={t.switchingShort} style={{ marginLeft: 12 }} />}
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
            <strong>{t.presetPartial}</strong>
            {failures.map((f) => (
              <span key={f.step}>
                {t.stepNames[f.step]}: {f.message}
              </span>
            ))}
          </div>
        )}

        <section aria-label={t.currentSettings} className="now-card">
          {cur ? (
            (
              [
                [t.display, t.displayTargets[cur.display], <Icon.Screen key="i" />],
                [t.audio, t.audioTargets[cur.audio], <Icon.Headphones key="i" />],
                [t.steam, steam, <Icon.Apps key="i" />],
              ] as const
            ).map(([label, value, icon]) => (
              <div key={label} className="now-item">
                <span className="now-item-icon">{icon}</span>
                <span className="now-item-label">{label}</span>
                <span className="now-item-value">{value}</span>
              </div>
            ))
          ) : (
            <span className="muted now-empty">{t.choosePresetAbove}</span>
          )}
        </section>

        <div style={{ flex: 1 }} />

        <div className="device-list">
          <span className="section-label">{t.connectedDevices}</span>
          {deviceRows(state, t).map((row) => (
            <DeviceChip key={row.key} row={row} />
          ))}
        </div>
      </div>
    </div>
  );
}
