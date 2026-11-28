import { useEffect, useState } from 'react';
import { api, useLiveState } from '../shared/api';
import { MODE_IDS, type AudioTarget, type DesktopState, type DisplayTarget, type ModeConfig, type ModeId, type SteamAction } from '../shared/types';
import { DeviceChip, deviceRows } from '../shared/devices';
import { useLanguage, useT } from '../shared/i18n';
import { DeviceIcon, Icon, Logo, Segmented, Spinner, options } from '../shared/ui';
import { useAppearance } from '../shared/theme';
import { PairDialog } from './PairDialog';
import { SettingsPanel } from './Settings';

const DISPLAY_TARGETS: DisplayTarget[] = ['monitor', 'tv', 'both'];
const AUDIO_TARGETS: AudioTarget[] = ['headphones', 'tv'];
const STEAM_ACTIONS: SteamAction[] = ['keep', 'window', 'bigPicture', 'close'];

export function App() {
  const { state, setState, connection } = useLiveState<DesktopState>();
  const [selected, setSelected] = useState<ModeId | null>(null);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [pairOpen, setPairOpen] = useState(false);
  const [edited, setEdited] = useState<Set<ModeId>>(new Set());
  const [error, setError] = useState<string | null>(null);
  useAppearance(state?.appearance);
  useLanguage(state?.language);
  const t = useT();

  // Show the active preset after startup.
  useEffect(() => {
    if (state && selected === null) setSelected(state.activeMode ?? 'couch');
  }, [state, selected]);

  if (!state || !selected) {
    return (
      <div className="boot">
        <span className="brand">
          <Logo size={32} />
        </span>
        <span className="muted">{connection === 'unauthorized' ? t.windowUnauthorized : t.connecting}</span>
      </div>
    );
  }

  const mode = state.modes[selected];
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
      setError(t.presetSaveFailed((e as Error).message));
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
      setError(t.activationFailed((e as Error).message));
    }
  };

  let buttonLabel = t.runPreset;
  if (isActivating) buttonLabel = t.switching;
  else if (isActive && edited.has(selected)) buttonLabel = t.applyChanges;
  else if (failedLast) buttonLabel = t.tryAgain;
  else if (isActive) buttonLabel = t.active;

  return (
    <div className="layout">
      <aside className="sidebar">
        <div className="brand">
          <Logo />
          <span style={{ flex: 1 }} />
          <button type="button" className="icon-btn" aria-label={t.settings} onClick={() => setSettingsOpen(true)}>
            <Icon.Gear />
          </button>
        </div>

        <nav aria-label={t.presets} className="mode-nav">
          <span className="section-label">{t.presets}</span>
          {MODE_IDS.map((id) => {
            const active = state.activeMode === id;
            const busy = state.activating && state.activatingMode === id;
            return (
              <button
                key={id}
                type="button"
                className={`mode-item${active ? ' active' : ''}`}
                aria-current={id === selected}
                onClick={() => setSelected(id)}
              >
                <span className="mode-name">{t.modeNames[id]}</span>
                {busy ? <span className="mode-tag busy">{t.tagSwitching}</span> : active && <span className="mode-tag">{t.tagActive}</span>}
              </button>
            );
          })}
        </nav>

        <div style={{ flex: 1 }} />

        <div className="connections">
          <span className="section-label small">{t.connectedDevices}</span>
          {deviceRows(state, t).map((row) => (
            <DeviceChip key={row.key} row={row} />
          ))}
          {state.phones.map((p) => {
            const problem = state.settings.system.remoteControl && state.remote.error !== null;
            return (
              <div className="chip" key={p.id}>
                <DeviceIcon icon={<Icon.Phone />} status={problem ? 'problem' : p.connected ? 'on' : 'off'} />
                <span className="chip-text">
                  <span>{p.name}</span>
                  <span>{problem ? t.phoneServerDown : p.connected ? t.connected : t.disconnected}</span>
                </span>
              </div>
            );
          })}
        </div>
      </aside>

      <main className="main">
        <div className="mode-header">
          <div className="mode-header-text">
            <span className="section-label">{isActive ? t.nowRunning : t.whatPresetDoes}</span>
            <h1 className="pixel mode-title">
              <span className="prompt" aria-hidden="true">
                &gt;
              </span>
              {t.modeNames[selected]}
            </h1>
          </div>
          <button
            type="button"
            className={`btn ${isActive && !needsReapply && !isActivating ? 'btn-active' : 'btn-primary'}`}
            onClick={activate}
            disabled={state.activating || (isActive && !needsReapply)}
            aria-disabled={isActive && !needsReapply}
          >
            {isActivating && <Spinner />}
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
              <strong>{t.presetPartial}</strong>
              {failures.map((f) => (
                <span key={f.step}>
                  {t.stepNames[f.step]}: {f.message}
                </span>
              ))}
            </div>
          )}

          <section className="card">
            <div className="card-head">
              <span className="icon-tile">
                <Icon.Screen />
              </span>
              <span className="card-title">
                <h3>{t.display}</h3>
                <span>{t.displayDesc}</span>
              </span>
            </div>
            <Segmented label={t.display} options={options(DISPLAY_TARGETS, t.displayTargets)} value={mode.display} onChange={(display) => updateMode({ display })} />
          </section>

          <section className="card">
            <div className="card-head">
              <span className="icon-tile">
                <Icon.Headphones />
              </span>
              <span className="card-title">
                <h3>{t.audio}</h3>
                <span>{t.audioDesc}</span>
              </span>
            </div>
            <Segmented label={t.audio} options={options(AUDIO_TARGETS, t.audioTargets)} value={mode.audio} onChange={(audio) => updateMode({ audio })} />
          </section>

          <section className="card card-apps">
            <div className="card-head">
              <span className="icon-tile">
                <Icon.Apps />
              </span>
              <span className="card-title">
                <h3>{t.apps}</h3>
                <span>{t.appsDesc}</span>
              </span>
            </div>
            <div className="app-row">
              <span className="card-title">
                <h4>{t.steam}</h4>
                <span>{t.steamActionDesc[mode.steam]}</span>
              </span>
              <Segmented label={t.steam} options={options(STEAM_ACTIONS, t.steamActions)} value={mode.steam} onChange={(steam) => updateMode({ steam })} />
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
          onAppearance={(appearance) => setState({ ...state, appearance })}
          onLanguage={(language) => setState({ ...state, language })}
        />
      )}
      {pairOpen && <PairDialog state={state} onClose={() => setPairOpen(false)} />}
      {connection !== 'open' && <div className="offline">{t.reconnecting}</div>}
    </div>
  );
}
