import { useEffect, useRef, useState } from 'react';
import { api } from '../shared/api';
import {
  THEME_COLOR_LABELS,
  THEME_MODE_LABELS,
  type Appearance,
  type ConnectionFilter,
  type DesktopState,
  type DeviceAssignments,
  type Hardware,
  type ModeChoice,
  type Settings,
  type ThemeColor,
  type ThemeMode,
} from '../shared/types';
import { DeviceIcon, Icon, Segmented, CheckRow, type Option } from '../shared/ui';

const modeChoices: Option<ModeChoice>[] = [
  { id: 'couch', label: 'Televize' },
  { id: 'desk', label: 'Počítač' },
  { id: 'none', label: 'Nic' },
];
const themeModes: Option<ThemeMode>[] = (['dark', 'light', 'system'] as const).map((id) => ({ id, label: THEME_MODE_LABELS[id] }));
const themeColors = Object.keys(THEME_COLOR_LABELS) as ThemeColor[];

const connectionChoices: Option<ConnectionFilter>[] = [
  { id: 'bluetoothOnly', label: 'Jen Bluetooth' },
  { id: 'any', label: 'Bluetooth i kabel' },
];

export function SettingsPanel(props: {
  state: DesktopState;
  onClose: () => void;
  onPair: () => void;
  onLocalChange: (s: Settings) => void;
  onAppearance: (a: Appearance) => void;
}) {
  const { state, onClose, onPair, onLocalChange, onAppearance } = props;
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
      setError(`Nastavení se neuložilo: ${(e as Error).message}`);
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
      setError(`Vzhled se neuložil: ${(e as Error).message}`);
    }
  };

  const removePhone = async (id: string) => {
    try {
      await api('DELETE', `/api/devices/${id}`);
    } catch (e) {
      setError(`Telefon se nepodařilo odebrat: ${(e as Error).message}`);
    }
  };

  const autoName = <T extends { name: string }>(list: T[] | undefined, pick: (x: T) => boolean) => {
    const found = list?.find(pick);
    return found ? `Automaticky (${found.name})` : 'Automaticky';
  };

  return (
    <div className="scrim" onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <aside role="dialog" aria-modal="true" aria-label="Nastavení" className="settings">
        <div className="settings-head">
          <h2>Nastavení</h2>
          <button ref={closeRef} type="button" className="icon-btn" aria-label="Zavřít nastavení" onClick={onClose}>
            <Icon.Close />
          </button>
        </div>

        {error && (
          <div className="notice error" role="alert">
            <strong>{error}</strong>
          </div>
        )}

        <section className="settings-section">
          <span className="section-label settings-label">Ovladač</span>
          <div className="settings-box">
            <div className="settings-row stacked">
              <span className="row-text">
                <span className="row-label">Po zapnutí</span>
                <span className="row-desc">Který preset aktivovat, když DualSense zapneš.</span>
              </span>
              <Segmented label="Po zapnutí" variant="grid" options={modeChoices} value={s.controller.onConnect} onChange={(onConnect) => setController({ onConnect })} />
            </div>
            <div className="settings-row stacked">
              <span className="row-text">
                <span className="row-label">Po vypnutí</span>
                <span className="row-desc">Který preset aktivovat, když ho vypneš nebo odpojíš.</span>
              </span>
              <Segmented label="Po vypnutí" variant="grid" options={modeChoices} value={s.controller.onDisconnect} onChange={(onDisconnect) => setController({ onDisconnect })} />
            </div>
            <div className="settings-row stacked" style={{ borderBottom: 'none' }}>
              <span className="row-text">
                <span className="row-label">Reagovat na</span>
                <span className="row-desc">Připojení kabelem se dá ignorovat, třeba kvůli nabíjení.</span>
              </span>
              <Segmented label="Reagovat na" variant="grid" options={connectionChoices} value={s.controller.connection} onChange={(connection) => setController({ connection })} />
            </div>
          </div>
          <span className="hint settings-note">Co přesně preset udělá s obrazem, zvukem a aplikacemi, nastavíš v hlavním okně u každého presetu.</span>
        </section>

        <section className="settings-section">
          <span className="section-label settings-label">Zařízení</span>
          <div className="settings-box">
            <DeviceSelect
              label="Monitor"
              value={s.devices.monitorPath}
              auto={autoName(hardware?.displays, (d) => d.isMonitor)}
              options={hardware?.displays.map((d) => ({ id: d.path, label: d.name })) ?? []}
              onChange={(monitorPath) => setDevices({ monitorPath })}
            />
            <DeviceSelect
              label="TV"
              value={s.devices.tvPath}
              auto={autoName(hardware?.displays, (d) => d.isTv)}
              options={hardware?.displays.map((d) => ({ id: d.path, label: d.name })) ?? []}
              onChange={(tvPath) => setDevices({ tvPath })}
            />
            <DeviceSelect
              label="Sluchátka"
              value={s.devices.headphonesAudioId}
              auto={autoName(hardware?.audio, (a) => a.isHeadphones)}
              options={hardware?.audio.map((a) => ({ id: a.id, label: a.name })) ?? []}
              onChange={(headphonesAudioId) => setDevices({ headphonesAudioId })}
            />
            <DeviceSelect
              label="Zvuk TV"
              value={s.devices.tvAudioId}
              auto={autoName(hardware?.audio, (a) => a.isTv)}
              options={hardware?.audio.map((a) => ({ id: a.id, label: a.name })) ?? []}
              onChange={(tvAudioId) => setDevices({ tvAudioId })}
              last
            />
          </div>
          <span className="hint settings-note">Couch je pozná podle názvu. Když se spletou, vyber je tady. Zvuk TV je vidět, jen když je TV zapnutá.</span>
        </section>

        <section className="settings-section">
          <span className="section-label settings-label">Systém</span>
          <div className="settings-box">
            <CheckRow
              label="Spustit po přihlášení"
              description="Couch se spustí s Windows a počká v oznamovací oblasti."
              checked={s.system.autostart}
              onChange={(autostart) => setSystem({ autostart })}
            />
            <CheckRow
              label="Ovládání z telefonu"
              description="Zapne malý webový server na domácí síti. Vypnutý neposlouchá na žádném portu."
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
                    Běží na <span className="mono">{state.remote.address}:{state.remote.port}</span>
                  </span>
                )}
                <span className="row-desc">Spárované telefony</span>
                {state.phones.length === 0 && <span className="hint">Zatím žádný.</span>}
                {state.phones.map((p) => (
                  <div className="phone-row" key={p.id}>
                    <DeviceIcon icon={<Icon.Phone />} status={p.connected ? 'on' : 'off'} />
                    <span className="chip-text" style={{ flex: 1 }}>
                      <span>{p.name}</span>
                      <span>{p.connected ? 'Připojeno' : p.lastSeen ? `Naposledy ${new Date(p.lastSeen).toLocaleString('cs-CZ', { dateStyle: 'short', timeStyle: 'short' })}` : 'Odpojeno'}</span>
                    </span>
                    <button type="button" className="small-btn" onClick={() => removePhone(p.id)}>
                      Odebrat
                    </button>
                  </div>
                ))}
                <button type="button" className="add-btn" onClick={onPair} disabled={!state.remote.running}>
                  <Icon.Plus />
                  {state.phones.length === 0 ? 'Spárovat telefon' : 'Spárovat další telefon'}
                </button>
              </div>
            )}
          </div>
        </section>

        <section className="settings-section">
          <span className="section-label settings-label">Vzhled</span>
          <div className="settings-box">
            <div className="settings-row stacked">
              <span className="row-text">
                <span className="row-label">Režim</span>
                <span className="row-desc">
                  {state.appearance.mode === 'system'
                    ? 'Podle nastavení Windows, telefon podle svého systému.'
                    : 'Tmavý se hodí k televizi v šeru, světlý k monitoru přes den.'}
                </span>
              </span>
              <Segmented label="Režim" variant="grid" options={themeModes} value={state.appearance.mode} onChange={(mode) => setAppearance({ mode })} />
            </div>
            <div className="settings-row stacked" style={{ borderBottom: 'none' }}>
              <span className="row-text">
                <span className="row-label" id="theme-color-label">
                  Barva
                </span>
                <span className="row-desc">Tlačítka, přepínače a zvýraznění v okně i v telefonu.</span>
              </span>
              <div role="radiogroup" aria-labelledby="theme-color-label" className="theme-grid">
                {themeColors.map((c) => {
                  const on = state.appearance.color === c;
                  return (
                    <button key={c} type="button" role="radio" aria-checked={on} data-color={c} className="theme-tile" onClick={() => setAppearance({ color: c })}>
                      <span className="theme-preview" aria-hidden="true">
                        <span className="theme-prompt">&gt;</span>
                        <span className="theme-bar" />
                        <span className="theme-btn">Spustit</span>
                      </span>
                      <span className="theme-name">
                        <span>{THEME_COLOR_LABELS[c]}</span>
                        {on && <Icon.Check size={16} />}
                      </span>
                    </button>
                  );
                })}
              </div>
            </div>
          </div>
          <span className="hint settings-note">Změna se projeví hned, bez restartu.</span>
        </section>

        <span style={{ flex: 1 }} />
        <span className="mono version">couch {state.version}</span>
      </aside>
    </div>
  );
}

function DeviceSelect(props: {
  label: string;
  value: string | null;
  auto: string;
  options: { id: string; label: string }[];
  onChange: (v: string | null) => void;
  last?: boolean;
}) {
  const { label, value, auto, options, onChange, last } = props;
  const id = `dev-${label}`;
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
              Nepřipojené zařízení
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
