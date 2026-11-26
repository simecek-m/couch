import { useEffect, useState } from 'react';
import { api, useLiveState } from '../shared/api';
import {
  AUDIO_LABELS,
  DISPLAY_LABELS,
  MODE_IDS,
  MODE_NAMES,
  STEAM_LABELS,
  STEP_LABELS,
  type AudioTarget,
  type DesktopState,
  type DeviceBattery,
  type DisplayTarget,
  type ModeConfig,
  type ModeId,
  type SteamAction,
} from '../shared/types';
import { DeviceIcon, Icon, Segmented, type DeviceStatus, type Option } from '../shared/ui';
import { PairDialog } from './PairDialog';
import { SettingsPanel } from './Settings';

const displayOptions: Option<DisplayTarget>[] = (['monitor', 'tv', 'both'] as const).map((id) => ({ id, label: DISPLAY_LABELS[id] }));
const audioOptions: Option<AudioTarget>[] = (['headphones', 'tv'] as const).map((id) => ({ id, label: AUDIO_LABELS[id] }));
const steamOptions: Option<SteamAction>[] = (['keep', 'window', 'bigPicture'] as const).map((id) => ({ id, label: STEAM_LABELS[id] }));

const CONTROLLER_LABEL = { none: 'Nepřipojeno', bluetooth: 'Bluetooth', usb: 'Kabel' } as const;

/** Slabá baterie: 20 % a méně a nenabíjí se. */
const isLow = (b: DeviceBattery) => b.percent !== null && b.percent <= 20 && !b.charging;

/** Procenta baterie s ikonou; při nabíjení blesk, pod 20 % červeně. */
function Battery({ battery }: { battery: DeviceBattery }) {
  if (battery.percent === null) return null;
  const p = Math.max(0, Math.min(100, battery.percent));
  const low = isLow(battery);
  const label = `Baterie ${p} %${battery.charging ? ', nabíjí se' : ''}`;
  return (
    <span className={`battery${low ? ' low' : ''}${battery.charging ? ' charging' : ''}`} title={label} aria-label={label} role="img">
      <svg width="22" height="12" viewBox="0 0 22 12" aria-hidden="true">
        <rect x="0.75" y="0.75" width="18" height="10.5" rx="2.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
        <rect x="20" y="3.5" width="1.75" height="5" rx="0.8" fill="currentColor" />
        <rect className="battery-fill" x="2.5" y="2.5" width={Math.max(1, (14.5 * p) / 100)} height="7" rx="1.2" />
        {battery.charging && <path d="M10.5 1.8 7.2 6.4h2.6l-1.2 3.8 3.5-4.9H9.5z" className="battery-bolt" />}
      </svg>
      <span>{p} %</span>
    </span>
  );
}

export function App() {
  const { state, setState, connection } = useLiveState<DesktopState>();
  const [selected, setSelected] = useState<ModeId | null>(null);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [pairOpen, setPairOpen] = useState(false);
  const [edited, setEdited] = useState<Set<ModeId>>(new Set());
  const [error, setError] = useState<string | null>(null);

  // Po startu ukázat aktivní mód.
  useEffect(() => {
    if (state && selected === null) setSelected(state.activeMode ?? 'couch');
  }, [state, selected]);

  if (!state || !selected) {
    return (
      <div className="boot">
        <span className="logo">couch</span>
        <span className="muted">{connection === 'unauthorized' ? 'Okno nemá přístup k Couchi. Otevři ho z ikony v liště.' : 'Připojuji…'}</span>
      </div>
    );
  }

  const mode = state.modes[selected];
  const controllerBattery = state.controller.connection !== 'none' ? state.batteries.find((b) => b.kind === 'controller') : undefined;
  const headset = state.batteries.find((b) => b.kind === 'headset');
  const isActive = state.activeMode === selected;
  const isActivating = state.activating && state.activatingMode === selected;
  const result = state.lastResult?.mode === selected ? state.lastResult : null;
  const failures = result?.steps.filter((s) => s.status === 'failed') ?? [];
  const failedLast = isActive && failures.length > 0;
  const needsReapply = isActive && (edited.has(selected) || failedLast);

  const updateMode = async (patch: Partial<ModeConfig>) => {
    const next = { ...mode, ...patch };
    setState({ ...state, modes: { ...state.modes, [selected]: next } });
    if (isActive) setEdited((s) => new Set(s).add(selected));
    try {
      setError(null);
      await api('PUT', `/api/modes/${selected}`, next);
    } catch (e) {
      setError(`Nastavení módu se neuložilo: ${(e as Error).message}`);
    }
  };

  const activate = async () => {
    const id = selected;
    setError(null);
    setEdited((s) => {
      const n = new Set(s);
      n.delete(id);
      return n;
    });
    try {
      await api('POST', `/api/modes/${id}/activate`);
    } catch (e) {
      setError(`Aktivace selhala: ${(e as Error).message}`);
    }
  };

  let buttonLabel = 'Aktivovat mód';
  if (isActivating) buttonLabel = 'Přepínám…';
  else if (isActive && edited.has(selected)) buttonLabel = 'Použít změny';
  else if (failedLast) buttonLabel = 'Zkusit znovu';
  else if (isActive) buttonLabel = 'Aktivní';

  return (
    <div className="layout">
      <aside className="sidebar">
        <div className="brand">
          <span className="brand-dot" />
          <span className="logo" style={{ fontSize: 28, flex: 1 }}>
            couch
          </span>
          <button type="button" className="icon-btn" aria-label="Nastavení" onClick={() => setSettingsOpen(true)}>
            <Icon.Gear />
          </button>
        </div>

        <nav aria-label="Módy" className="mode-nav">
          <span className="section-label" style={{ marginBottom: 4 }}>
            Módy
          </span>
          {MODE_IDS.map((id) => {
            const active = state.activeMode === id;
            const busy = state.activating && state.activatingMode === id;
            return (
              <button key={id} type="button" className="mode-item" aria-current={id === selected} onClick={() => setSelected(id)}>
                <span className="mode-name display">{MODE_NAMES[id]}</span>
                <span className={`mode-tag${active ? ' on' : ''}`}>{busy ? 'Přepínám' : active ? 'Aktivní' : 'Neaktivní'}</span>
              </button>
            );
          })}
        </nav>

        <div style={{ flex: 1 }} />

        <div className="connections">
          <span className="section-label small">Připojení</span>
          {(() => {
            const connected = state.controller.connection !== 'none';
            // Baterie přečtená, ale bez hodnoty = ovladač hlásí chybu nabíjení nebo nejde číst.
            const problem = connected && controllerBattery !== undefined && (controllerBattery.percent === null || isLow(controllerBattery));
            const status: DeviceStatus = !connected ? 'off' : problem ? 'problem' : 'on';
            const detail = problem && controllerBattery?.percent === null ? 'Baterie nejde přečíst' : CONTROLLER_LABEL[state.controller.connection];
            return (
              <div className="chip">
                <DeviceIcon icon={<Icon.Gamepad />} status={status} />
                <span className="chip-text">
                  <span>{state.controller.name ?? 'DualSense'}</span>
                  <span>{detail}</span>
                </span>
                {controllerBattery && <Battery battery={controllerBattery} />}
              </div>
            );
          })()}
          {headset && (
            <div className="chip">
              <DeviceIcon icon={<Icon.Headphones />} status={headset.percent === null ? 'off' : isLow(headset) ? 'problem' : 'on'} />
              <span className="chip-text">
                <span>{headset.name}</span>
                <span>{headset.percent === null ? 'Vypnutá' : headset.charging ? 'Nabíjí se' : isLow(headset) ? 'Slabá baterie' : 'Připojeno'}</span>
              </span>
              <Battery battery={headset} />
            </div>
          )}
          {state.phones.map((p) => {
            const problem = state.settings.system.remoteControl && state.remote.error !== null;
            return (
              <div className="chip" key={p.id}>
                <DeviceIcon icon={<Icon.Phone />} status={problem ? 'problem' : p.connected ? 'on' : 'off'} />
                <span className="chip-text">
                  <span>{p.name}</span>
                  <span>{problem ? 'Server pro telefon neběží' : p.connected ? 'Připojeno' : 'Odpojeno'}</span>
                </span>
              </div>
            );
          })}
        </div>
      </aside>

      <main className="main">
        <div className="mode-header">
          <div className="mode-header-text">
            <span className="section-label">Co udělá mód</span>
            <h1 className="display mode-title">{MODE_NAMES[selected]}</h1>
          </div>
          <button
            type="button"
            className={`btn ${isActive && !needsReapply && !isActivating ? 'btn-active' : 'btn-primary'}`}
            onClick={activate}
            disabled={state.activating || (isActive && !needsReapply)}
            aria-disabled={isActive && !needsReapply}
          >
            {isActivating && <span className="spinner" />}
            {buttonLabel}
          </button>
        </div>

        <div className="cards">
          {error && (
            <div className="notice error" role="alert">
              <strong>{error}</strong>
            </div>
          )}
          {failures.length > 0 && !isActivating && (
            <div className="notice error" role="status">
              <strong>Mód se nepřepnul celý</strong>
              {failures.map((f) => (
                <span key={f.step}>
                  {STEP_LABELS[f.step]}: {f.message}
                </span>
              ))}
            </div>
          )}

          <section className="card">
            <div className="card-row">
              <div className="card-head">
                <span className="icon-tile">
                  <Icon.Screen />
                </span>
                <span className="card-title">
                  <h3>Obraz</h3>
                  <span>Kam posílat obraz</span>
                </span>
              </div>
              <Segmented label="Obraz" options={displayOptions} value={mode.display} onChange={(display) => updateMode({ display })} />
            </div>
          </section>

          <section className="card">
            <div className="card-row">
              <div className="card-head">
                <span className="icon-tile">
                  <Icon.Headphones />
                </span>
                <span className="card-title">
                  <h3>Zvuk</h3>
                  <span>Kam posílat zvuk</span>
                </span>
              </div>
              <Segmented label="Zvuk" options={audioOptions} value={mode.audio} onChange={(audio) => updateMode({ audio })} />
            </div>
          </section>

          <section className="card">
            <div className="card-head" style={{ flex: 'none' }}>
              <span className="icon-tile">
                <Icon.Apps />
              </span>
              <span className="card-title">
                <h3>Aplikace</h3>
                <span>Co se má stát s aplikacemi</span>
              </span>
            </div>
            <div className="app-rows">
              <div className="app-row">
                <span className="app-row-text">
                  <span className="app-name">Steam</span>
                  <span className="hint">Okno a Big Picture Steam zároveň spustí</span>
                </span>
                <Segmented label="Steam" options={steamOptions} value={mode.steam} onChange={(steam) => updateMode({ steam })} />
              </div>
            </div>
          </section>
        </div>
      </main>

      {settingsOpen && (
        <SettingsPanel
          state={state}
          onClose={() => setSettingsOpen(false)}
          onPair={() => setPairOpen(true)}
          onLocalChange={(settings) => setState({ ...state, settings })}
        />
      )}
      {pairOpen && <PairDialog state={state} onClose={() => setPairOpen(false)} />}
      {connection !== 'open' && <div className="offline">Spojení s Couchem se obnovuje…</div>}
    </div>
  );
}
