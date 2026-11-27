import { useEffect, useRef, useState } from 'react';
import { api } from '../shared/api';
import { LANGUAGE_NAMES, LANGUAGES, useT } from '../shared/i18n';
import {
  THEME_COLORS,
  type Appearance,
  type ConnectionFilter,
  type DesktopState,
  type DeviceAssignments,
  type Hardware,
  type Language,
  type ModeChoice,
  type Settings,
  type ThemeMode,
} from '../shared/types';
import { DeviceIcon, Icon, Segmented, CheckRow, options } from '../shared/ui';

const MODE_CHOICES: ModeChoice[] = ['couch', 'desk', 'none'];
const THEME_MODES: ThemeMode[] = ['dark', 'light', 'system'];
const CONNECTION_CHOICES: ConnectionFilter[] = ['bluetoothOnly', 'any'];

export function SettingsPanel(props: {
  state: DesktopState;
  onClose: () => void;
  onPair: () => void;
  onLocalChange: (s: Settings) => void;
  onAppearance: (a: Appearance) => void;
  onLanguage: (l: Language) => void;
}) {
  const { state, onClose, onPair, onLocalChange, onAppearance, onLanguage } = props;
  const t = useT();
  const s = state.settings;
  const [hardware, setHardware] = useState<Hardware | null>(null);
  const [error, setError] = useState<string | null>(null);
  const closeRef = useRef<HTMLButtonElement>(null);

  // Fokus jen při otevření; onClose je při každém vykreslení nová funkce a fokus by skákal nahoru.
  useEffect(() => {
    closeRef.current?.focus();
  }, []);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);

  // Seznam displejů a zvukových výstupů pro přiřazení; obnovit, když se změní připojená zařízení.
  useEffect(() => {
    api<Hardware>('GET', '/api/hardware')
      .then(setHardware)
      .catch(() => setHardware({ displays: [], audio: [] }));
  }, [state.volume, state.activeMode]);

  const save = async (patch: Partial<Settings>) => {
    onLocalChange({ ...s, ...patch });
    try {
      setError(null);
      await api('PUT', '/api/settings', patch);
    } catch (e) {
      setError(t.settingsSaveFailed((e as Error).message));
    }
  };

  const setController = (patch: Partial<Settings['controller']>) => save({ controller: { ...s.controller, ...patch } });
  const setSystem = (patch: Partial<Settings['system']>) => save({ system: { ...s.system, ...patch } });
  const setDevices = (patch: Partial<DeviceAssignments>) => save({ devices: { ...s.devices, ...patch } });

  const setAppearance = async (patch: Partial<Appearance>) => {
    const appearance = { ...state.appearance, ...patch };
    onAppearance(appearance);
    try {
      setError(null);
      await api('PUT', '/api/settings', { appearance });
    } catch (e) {
      setError(t.appearanceSaveFailed((e as Error).message));
    }
  };

  const setLanguage = async (language: Language) => {
    onLanguage(language);
    try {
      setError(null);
      await api('PUT', '/api/settings', { language });
    } catch (e) {
      setError(t.settingsSaveFailed((e as Error).message));
    }
  };

  const removePhone = async (id: string) => {
    try {
      await api('DELETE', `/api/devices/${id}`);
    } catch (e) {
      setError(t.phoneRemoveFailed((e as Error).message));
    }
  };

  const autoName = <T extends { name: string }>(list: T[] | undefined, pick: (x: T) => boolean) => {
    const found = list?.find(pick);
    return found ? t.automaticWith(found.name) : t.automatic;
  };

  const modeChoices = options(MODE_CHOICES, t.modeChoices);
  const connectionChoices = options(CONNECTION_CHOICES, t.connectionChoices);

  return (
    <div className="scrim" onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <aside role="dialog" aria-modal="true" aria-label={t.settings} className="settings">
        <div className="settings-head">
          <h2>{t.settings}</h2>
          <button ref={closeRef} type="button" className="icon-btn" aria-label={t.closeSettings} onClick={onClose}>
            <Icon.Close />
          </button>
        </div>

        {error && (
          <div className="notice error" role="alert">
            <strong>{error}</strong>
          </div>
        )}

        <section className="settings-section">
          <span className="section-label settings-label">{t.controller}</span>
          <div className="settings-box">
            <div className="settings-row stacked">
              <span className="row-text">
                <span className="row-label">{t.onConnect}</span>
                <span className="row-desc">{t.onConnectDesc}</span>
              </span>
              <Segmented label={t.onConnect} variant="grid" options={modeChoices} value={s.controller.onConnect} onChange={(onConnect) => setController({ onConnect })} />
            </div>
            <div className="settings-row stacked">
              <span className="row-text">
                <span className="row-label">{t.onDisconnect}</span>
                <span className="row-desc">{t.onDisconnectDesc}</span>
              </span>
              <Segmented label={t.onDisconnect} variant="grid" options={modeChoices} value={s.controller.onDisconnect} onChange={(onDisconnect) => setController({ onDisconnect })} />
            </div>
            <div className="settings-row stacked" style={{ borderBottom: 'none' }}>
              <span className="row-text">
                <span className="row-label">{t.reactTo}</span>
                <span className="row-desc">{t.reactToDesc}</span>
              </span>
              <Segmented label={t.reactTo} variant="grid" options={connectionChoices} value={s.controller.connection} onChange={(connection) => setController({ connection })} />
            </div>
          </div>
          <span className="hint settings-note">{t.controllerNote}</span>
        </section>

        <section className="settings-section">
          <span className="section-label settings-label">{t.devices}</span>
          <div className="settings-box">
            <DeviceSelect
              id="dev-monitor"
              label={t.monitor}
              value={s.devices.monitorPath}
              auto={autoName(hardware?.displays, (d) => d.isMonitor)}
              options={hardware?.displays.map((d) => ({ id: d.path, label: d.name })) ?? []}
              onChange={(monitorPath) => setDevices({ monitorPath })}
            />
            <DeviceSelect
              id="dev-tv"
              label={t.tv}
              value={s.devices.tvPath}
              auto={autoName(hardware?.displays, (d) => d.isTv)}
              options={hardware?.displays.map((d) => ({ id: d.path, label: d.name })) ?? []}
              onChange={(tvPath) => setDevices({ tvPath })}
            />
            <DeviceSelect
              id="dev-headphones"
              label={t.headphones}
              value={s.devices.headphonesAudioId}
              auto={autoName(hardware?.audio, (a) => a.isHeadphones)}
              options={hardware?.audio.map((a) => ({ id: a.id, label: a.name })) ?? []}
              onChange={(headphonesAudioId) => setDevices({ headphonesAudioId })}
            />
            <DeviceSelect
              id="dev-tv-audio"
              label={t.tvAudio}
              value={s.devices.tvAudioId}
              auto={autoName(hardware?.audio, (a) => a.isTv)}
              options={hardware?.audio.map((a) => ({ id: a.id, label: a.name })) ?? []}
              onChange={(tvAudioId) => setDevices({ tvAudioId })}
              last
            />
          </div>
          <span className="hint settings-note">{t.devicesNote}</span>
        </section>

        <section className="settings-section">
          <span className="section-label settings-label">{t.system}</span>
          <div className="settings-box">
            <CheckRow label={t.autostart} description={t.autostartDesc} checked={s.system.autostart} onChange={(autostart) => setSystem({ autostart })} />
            <CheckRow
              label={t.remoteControl}
              description={t.remoteControlDesc}
              checked={s.system.remoteControl}
              onChange={(remoteControl) => setSystem({ remoteControl })}
              last={!s.system.remoteControl}
            />
            {s.system.remoteControl && (
              <div className="phones">
                {state.remote.error && (
                  <div className="notice error">
                    <strong>{state.remote.error}</strong>
                  </div>
                )}
                {state.remote.running && state.remote.address && (
                  <span className="hint">
                    {t.runningOn}{' '}
                    <span className="mono">
                      {state.remote.address}:{state.remote.port}
                    </span>
                  </span>
                )}
                <span className="row-desc">{t.pairedPhones}</span>
                {state.phones.length === 0 && <span className="hint">{t.noneYet}</span>}
                {state.phones.map((p) => (
                  <div className="phone-row" key={p.id}>
                    <DeviceIcon icon={<Icon.Phone />} status={p.connected ? 'on' : 'off'} />
                    <span className="chip-text" style={{ flex: 1 }}>
                      <span>{p.name}</span>
                      <span>
                        {p.connected
                          ? t.connected
                          : p.lastSeen
                            ? t.lastSeen(new Date(p.lastSeen).toLocaleString(t.locale, { dateStyle: 'short', timeStyle: 'short' }))
                            : t.disconnected}
                      </span>
                    </span>
                    <button type="button" className="small-btn" onClick={() => removePhone(p.id)}>
                      {t.remove}
                    </button>
                  </div>
                ))}
                <button type="button" className="add-btn" onClick={onPair} disabled={!state.remote.running}>
                  <Icon.Plus />
                  {state.phones.length === 0 ? t.pairPhone : t.pairAnotherPhone}
                </button>
              </div>
            )}
          </div>
        </section>

        <section className="settings-section">
          <span className="section-label settings-label">{t.appearance}</span>
          <div className="settings-box">
            <div className="settings-row stacked">
              <span className="row-text">
                <span className="row-label">{t.themeMode}</span>
                <span className="row-desc">{state.appearance.mode === 'system' ? t.themeModeSystemDesc : t.themeModeDesc}</span>
              </span>
              <Segmented label={t.themeMode} variant="grid" options={options(THEME_MODES, t.themeModes)} value={state.appearance.mode} onChange={(mode) => setAppearance({ mode })} />
            </div>
            <div className="settings-row stacked" style={{ borderBottom: 'none' }}>
              <span className="row-text">
                <span className="row-label" id="theme-color-label">
                  {t.themeColor}
                </span>
                <span className="row-desc">{t.themeColorDesc}</span>
              </span>
              <div role="radiogroup" aria-labelledby="theme-color-label" className="theme-grid">
                {THEME_COLORS.map((c) => {
                  const on = state.appearance.color === c;
                  return (
                    <button key={c} type="button" role="radio" aria-checked={on} data-color={c} className="theme-tile" onClick={() => setAppearance({ color: c })}>
                      <span className="theme-preview" aria-hidden="true">
                        <span className="theme-prompt">&gt;</span>
                        <span className="theme-bar" />
                        <span className="theme-btn">{t.themePreviewButton}</span>
                      </span>
                      <span className="theme-name">
                        <span>{t.themeColors[c]}</span>
                        {on && <Icon.Check size={16} />}
                      </span>
                    </button>
                  );
                })}
              </div>
            </div>
          </div>
          <span className="hint settings-note">{t.appearanceNote}</span>
        </section>

        <section className="settings-section">
          <span className="section-label settings-label">{t.language}</span>
          <div className="settings-box">
            <div className="settings-row stacked" style={{ borderBottom: 'none' }}>
              <Segmented label={t.language} variant="grid" options={options(LANGUAGES, LANGUAGE_NAMES)} value={state.language} onChange={setLanguage} />
            </div>
          </div>
        </section>

        <span style={{ flex: 1 }} />
        <span className="mono version">couch {state.version}</span>
      </aside>
    </div>
  );
}

function DeviceSelect(props: {
  id: string;
  label: string;
  value: string | null;
  auto: string;
  options: { id: string; label: string }[];
  onChange: (v: string | null) => void;
  last?: boolean;
}) {
  const { id, label, value, auto, options, onChange, last } = props;
  const t = useT();
  const missing = value !== null && !options.some((o) => o.id === value);
  return (
    <div className="settings-row device-row" style={last ? { borderBottom: 'none' } : undefined}>
      <label htmlFor={id} className="row-label">
        {label}
      </label>
      <span className="select-wrap">
        <select id={id} className="select" value={value ?? ''} onChange={(e) => onChange(e.target.value || null)}>
          <option value="">{auto}</option>
          {missing && (
            <option value={value!} className="option-missing">
              {t.missingDevice}
            </option>
          )}
          {options.map((o) => (
            <option key={o.id} value={o.id}>
              {o.label}
            </option>
          ))}
        </select>
        <Icon.ChevronDown />
      </span>
    </div>
  );
}
