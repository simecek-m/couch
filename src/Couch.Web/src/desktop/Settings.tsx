import { useEffect, useRef, useState, type ReactNode } from 'react';
import { api } from '../shared/api';
import { LANGUAGE_NAMES, LANGUAGES, useT } from '../shared/i18n';
import {
  SETTINGS_SECTIONS,
  THEME_COLORS,
  type Appearance,
  type ConnectionFilter,
  type DesktopState,
  type DeviceAssignments,
  type Hardware,
  type Language,
  type ModeChoice,
  type PluginInfo,
  type Settings,
  type SettingsSection,
  type ThemeMode,
} from '../shared/types';
import { KIND_ICONS } from '../shared/devices';
import { DeviceIcon, Icon, Logo, PX, Segmented, CheckRow, options } from '../shared/ui';

const MODE_CHOICES: ModeChoice[] = ['couch', 'desk', 'none'];
const THEME_MODES: ThemeMode[] = ['dark', 'light', 'system'];
const CONNECTION_CHOICES: ConnectionFilter[] = ['bluetoothOnly', 'any'];

const REPO = 'https://github.com/simecek-m/couch';

/** Section icons in the navigation. */
const SECTION_ICONS: Record<SettingsSection, string> = {
  general: PX.gear,
  look: 'M7 1h2v2h-2z M6 3h4v2h-4z M5 5h6v2h-6z M4 7h8v5h-8z M5 12h6v2h-6z M6 8h1v3h-1z',
  controller: PX.pad,
  devices: PX.display,
  phone: PX.phone,
  plugins: PX.apps,
  about: 'M1 1h14v14h-14z M2 2h12v12h-12z M7 4h2v2h-2z M7 7h2v5h-2z',
};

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
  const [section, setSection] = useState<SettingsSection>('general');
  const [hardware, setHardware] = useState<Hardware | null>(null);
  const [error, setError] = useState<string | null>(null);
  const closeRef = useRef<HTMLButtonElement>(null);
  const bodyRef = useRef<HTMLDivElement>(null);

  // Focus only on open; onClose is a new function on every render and focus would jump to the top.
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

  // List of displays and audio outputs for assignment; refresh when connected devices change.
  useEffect(() => {
    api<Hardware>('GET', '/api/hardware')
      .then(setHardware)
      .catch(() => setHardware({ displays: [], audio: [] }));
  }, [state.volume, state.activeMode]);

  const pick = (id: SettingsSection) => {
    setSection(id);
    setError(null);
    bodyRef.current?.scrollTo({ top: 0 });
  };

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

  const openLogs = async () => {
    try {
      setError(null);
      await api('POST', '/api/logs/open');
    } catch (e) {
      setError(t.openLogsFailed((e as Error).message));
    }
  };

  const pluginAction = async (path: string) => {
    try {
      setError(null);
      await api('POST', path);
    } catch (e) {
      setError(t.pluginsActionFailed((e as Error).message));
    }
  };

  // Built-in plugins are on unless listed in disabled, community ones are off unless listed in enabled.
  const pluginOn = (p: PluginInfo) => (p.builtIn ? !s.plugins.disabled.includes(p.id) : s.plugins.enabled.includes(p.id));
  const setPlugin = (p: PluginInfo, on: boolean) => {
    const { enabled, disabled } = s.plugins;
    const toggle = (list: string[], add: boolean) => (add ? [...list.filter((x) => x !== p.id), p.id] : list.filter((x) => x !== p.id));
    save({ plugins: p.builtIn ? { enabled, disabled: toggle(disabled, !on) } : { enabled: toggle(enabled, on), disabled } });
  };
  const builtInPlugins = state.plugins.list.filter((p) => p.builtIn);
  const communityPlugins = state.plugins.list.filter((p) => !p.builtIn);
  const enabledPluginCount = state.plugins.list.filter((p) => p.id && pluginOn(p)).length;

  /** A plugin with its device-kind icon (green running, red failed, gray off) and a toggle; a broken folder has no toggle. */
  const pluginRow = (p: PluginInfo, last: boolean) => {
    const kind = KIND_ICONS[p.kinds[0] ?? 'other']();
    if (!p.id) {
      return (
        <div key={p.folder} className="settings-row plugin-row" style={last ? { borderBottom: 'none' } : undefined}>
          <DeviceIcon icon={<Icon.Apps />} status="problem" />
          <span className="row-text">
            <span className="row-label">{p.name}</span>
            <span className="row-desc error-text">{t.pluginBroken(p.error ?? '')}</span>
          </span>
        </div>
      );
    }
    const on = pluginOn(p);
    return (
      <CheckRow
        key={p.id}
        icon={<DeviceIcon icon={kind} status={!on ? 'off' : p.error ? 'problem' : 'on'} />}
        label={p.name}
        description={
          <>
            <span className="mono">{p.version}</span>
            {p.description && <> · {p.description}</>}
            {on && p.error && (
              <>
                <br />
                <span className="error-text">{t.pluginLoadFailed(p.error)}</span>
              </>
            )}
          </>
        }
        checked={on}
        onChange={(v) => setPlugin(p, v)}
        last={last}
      />
    );
  };

  const autoName = <T extends { name: string }>(list: T[] | undefined, match: (x: T) => boolean) => {
    const found = list?.find(match);
    return found ? t.automaticWith(found.name) : t.automatic;
  };

  const modeChoices = options(MODE_CHOICES, t.modeChoices);
  const connectionChoices = options(CONNECTION_CHOICES, t.connectionChoices);
  const remoteOn = s.system.remoteControl;
  const automationOn = s.controller.enabled;
  const pairedPhoneCount = state.phones.length;
  const sec = t.settingsSections[section];

  return (
    <div className="scrim center" onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <div role="dialog" aria-modal="true" aria-labelledby="settings-title" className="settings">
        <nav aria-label={t.settingsNav} className="settings-nav">
          <h2 id="settings-title">{t.settings}</h2>
          {SETTINGS_SECTIONS.map((id) => {
            const current = id === section;
            const badge =
              id === 'phone'
                ? remoteOn
                  ? String(pairedPhoneCount)
                  : t.offBadge
                : id === 'controller' && !automationOn
                  ? t.offBadge
                  : id === 'plugins'
                    ? String(enabledPluginCount)
                    : null;
            const badgeOn = (id === 'phone' && remoteOn) || (id === 'plugins' && enabledPluginCount > 0);
            const badgeLabel = id === 'phone' && remoteOn ? t.pairedPhoneCount(pairedPhoneCount) : id === 'plugins' ? t.enabledPluginCount(enabledPluginCount) : undefined;
            return (
              <button key={id} type="button" className="settings-nav-item" data-section={id} aria-current={current ? 'page' : undefined} onClick={() => pick(id)}>
                <svg className="px-icon" width={16} height={16} viewBox="0 0 16 16" aria-hidden="true">
                  <path d={SECTION_ICONS[id]} fill="currentColor" fillRule="evenodd" />
                </svg>
                <span className="settings-nav-label">{t.settingsSections[id].label}</span>
                {badge && (
                  <span className={`mono settings-nav-badge${badgeOn ? ' on' : ''}`} aria-label={badgeLabel}>
                    {badge}
                  </span>
                )}
              </button>
            );
          })}
        </nav>

        <div className="settings-main">
          <div className="settings-head">
            <span className="row-text">
              <h3>{sec.title}</h3>
              <span className="settings-desc">{sec.desc}</span>
            </span>
            <button ref={closeRef} type="button" className="icon-btn" aria-label={t.closeSettings} onClick={onClose}>
              <Icon.Close />
            </button>
          </div>

          <div className="settings-body" ref={bodyRef}>
            {error && (
              <div className="notice error" role="alert">
                <strong>{error}</strong>
              </div>
            )}

            {section === 'general' && (
              <div className="settings-box">
                <Row label={t.language} desc={t.languageDesc}>
                  <Segmented label={t.language} variant="grid" options={options(LANGUAGES, LANGUAGE_NAMES)} value={state.language} onChange={setLanguage} />
                </Row>
                <CheckRow label={t.autostart} description={t.autostartDesc} checked={s.system.autostart} onChange={(autostart) => setSystem({ autostart })} last />
              </div>
            )}

            {section === 'look' && (
              <>
                <div className="settings-box">
                  <div className="settings-row stacked" style={{ borderBottom: 'none' }}>
                    <span className="row-text">
                      <span className="row-label">{t.themeMode}</span>
                      <span className="row-desc">{t.themeModeDesc}</span>
                    </span>
                    <Segmented label={t.themeMode} variant="grid" options={options(THEME_MODES, t.themeModes)} value={state.appearance.mode} onChange={(mode) => setAppearance({ mode })} />
                  </div>
                </div>
                <div className="settings-box">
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
              </>
            )}

            {section === 'controller' && (
              <>
                <div className="settings-box">
                  <CheckRow label={t.reactToController} description={t.reactToControllerDesc} checked={automationOn} onChange={(enabled) => setController({ enabled })} last />
                </div>
                {!automationOn && (
                  <div className="notice" role="status">
                    {t.automationPaused}
                  </div>
                )}
                <div className={`settings-box${automationOn ? '' : ' disabled'}`}>
                  <Row label={t.onConnect} desc={t.onConnectDesc}>
                    <Segmented label={t.onConnect} variant="grid" options={modeChoices} value={s.controller.onConnect} onChange={(onConnect) => setController({ onConnect })} disabled={!automationOn} />
                  </Row>
                  <Row label={t.onDisconnect} desc={t.onDisconnectDesc}>
                    <Segmented label={t.onDisconnect} variant="grid" options={modeChoices} value={s.controller.onDisconnect} onChange={(onDisconnect) => setController({ onDisconnect })} disabled={!automationOn} />
                  </Row>
                  <Row label={t.reactTo} desc={t.reactToDesc} last>
                    <Segmented label={t.reactTo} variant="grid" options={connectionChoices} value={s.controller.connection} onChange={(connection) => setController({ connection })} disabled={!automationOn} />
                  </Row>
                </div>
                <span className="hint settings-note">{t.controllerNote}</span>
              </>
            )}

            {section === 'devices' && (
              <>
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
              </>
            )}

            {section === 'phone' && (
              <>
                <div className="settings-box">
                  <CheckRow
                    label={t.remoteControl}
                    description={t.remoteControlDesc}
                    checked={remoteOn}
                    onChange={(remoteControl) => setSystem({ remoteControl })}
                    last={!remoteOn || !state.remote.running || !state.remote.address}
                  />
                  {remoteOn && state.remote.running && state.remote.address && (
                    <div className="settings-row" style={{ borderBottom: 'none' }}>
                      <span className="hint">
                        {t.runningOn}{' '}
                        <span className="mono address">
                          {state.remote.address}:{state.remote.port}
                        </span>
                      </span>
                    </div>
                  )}
                </div>
                {remoteOn && state.remote.error && (
                  <div className="notice error">
                    <strong>{state.remote.error}</strong>
                  </div>
                )}

                {remoteOn && (
                  <section className="settings-section" aria-labelledby="paired-label">
                    <span className="section-label settings-label" id="paired-label">
                      {t.pairedPhones}
                    </span>
                    <div className="settings-box">
                      {state.phones.length === 0 && <div className="settings-row hint" style={{ borderBottom: 'none' }}>{t.noneYet}</div>}
                      {state.phones.map((p, i) => (
                        <div className="settings-row phone-row" key={p.id} style={i === state.phones.length - 1 ? { borderBottom: 'none' } : undefined}>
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
                    </div>
                    <button type="button" className="add-btn" onClick={onPair} disabled={!state.remote.running}>
                      <Icon.Plus />
                      {state.phones.length === 0 ? t.pairPhone : t.pairAnotherPhone}
                    </button>
                  </section>
                )}
              </>
            )}

            {section === 'plugins' && (
              <>
                <section className="settings-section" aria-labelledby="plugins-builtin-label">
                  <span className="section-label settings-label" id="plugins-builtin-label">
                    {t.pluginsBuiltIn}
                  </span>
                  <div className="settings-box">{builtInPlugins.map((p, i) => pluginRow(p, i === builtInPlugins.length - 1))}</div>
                </section>
                <section className="settings-section" aria-labelledby="plugins-community-label">
                  <span className="section-label settings-label" id="plugins-community-label">
                    {t.pluginsCommunity}
                  </span>
                  <div className="settings-box">
                    {communityPlugins.length === 0 && (
                      <div className="settings-row hint" style={{ borderBottom: 'none' }}>
                        {t.noCommunityPlugins}
                      </div>
                    )}
                    {communityPlugins.map((p, i) => pluginRow(p, i === communityPlugins.length - 1))}
                  </div>
                  <div className="about-actions">
                    <button type="button" className="small-btn" title={state.plugins.directory} onClick={() => pluginAction('/api/plugins/open')}>
                      <Icon.Folder />
                      {t.openPluginsFolder}
                    </button>
                    <button type="button" className="small-btn" onClick={() => pluginAction('/api/plugins/rescan')}>
                      <Icon.Reload />
                      {t.reloadPlugins}
                    </button>
                  </div>
                  <span className="hint settings-note">
                    {t.pluginsNote}
                    <br />
                    <span className="mono">{state.plugins.directory}</span>
                  </span>
                </section>
              </>
            )}

            {section === 'about' && (
              <>
                <div className="settings-box about-hero">
                  <span className="about-logo">
                    <Logo size={40} markSize={66} shadow={5} />
                  </span>
                  <span className="about-tagline">{t.tagline}</span>
                  <span className="mono about-version">{t.versionTag(state.version)}</span>
                </div>
                <div className="settings-box">
                  <AboutRow label={t.aboutVersion}>
                    <span className="mono about-value strong">{state.version}</span>
                  </AboutRow>
                  <AboutRow label={t.aboutReleased}>
                    <span className="about-value">
                      {state.releaseDate ? new Date(`${state.releaseDate}T00:00:00`).toLocaleDateString(t.locale, { dateStyle: 'long' }) : t.devBuild}
                    </span>
                  </AboutRow>
                  <AboutRow label={t.aboutAuthor}>
                    <span className="about-value">Martin Šimeček</span>
                  </AboutRow>
                  <AboutRow label={t.aboutSource}>
                    <a className="about-value link" href={REPO} target="_blank" rel="noopener noreferrer">
                      github.com/simecek-m/couch
                    </a>
                  </AboutRow>
                  <AboutRow label={t.aboutLicense} last>
                    <a className="about-value link" href={`${REPO}/blob/master/LICENSE`} target="_blank" rel="noopener noreferrer">
                      MIT
                    </a>
                  </AboutRow>
                </div>
                <div className="about-actions">
                  <a className="small-btn" href={`${REPO}/releases`} target="_blank" rel="noopener noreferrer">
                    {t.whatsNew}
                  </a>
                  <a className="small-btn" href={`${REPO}/issues/new`} target="_blank" rel="noopener noreferrer">
                    {t.reportBug}
                  </a>
                  <button type="button" className="small-btn" onClick={openLogs}>
                    {t.openLogs}
                  </button>
                </div>
              </>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

/** Settings row: description on the left, control on the right. */
function Row(props: { label: string; desc: string; last?: boolean; children: ReactNode }) {
  return (
    <div className="settings-row" style={props.last ? { borderBottom: 'none' } : undefined}>
      <span className="row-text">
        <span className="row-label">{props.label}</span>
        <span className="row-desc">{props.desc}</span>
      </span>
      <div className="row-control">{props.children}</div>
    </div>
  );
}

function AboutRow(props: { label: string; last?: boolean; children: ReactNode }) {
  return (
    <div className="settings-row about-row" style={props.last ? { borderBottom: 'none' } : undefined}>
      <span className="row-label">{props.label}</span>
      {props.children}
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
