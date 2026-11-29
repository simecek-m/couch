export type ModeId = 'couch' | 'desk';
export type DisplayTarget = 'monitor' | 'tv' | 'both';
export type AudioTarget = 'headphones' | 'tv';
export type SteamAction = 'keep' | 'window' | 'bigPicture' | 'close';
export type ModeChoice = 'couch' | 'desk' | 'none';
export type ConnectionFilter = 'bluetoothOnly' | 'any';
export type ControllerConnection = 'none' | 'bluetooth' | 'usb';
export type StepStatus = 'ok' | 'alreadySet' | 'skipped' | 'failed';
export type ThemeMode = 'dark' | 'light' | 'system';
export type ThemeColor = 'pink' | 'orange' | 'yellow' | 'green' | 'teal' | 'blue' | 'violet' | 'coral';
/** UI language, the same on the PC and the phone. */
export type Language = 'cs' | 'en';
/** Sections of the settings dialog on the PC. */
export type SettingsSection = 'general' | 'look' | 'controller' | 'devices' | 'phone' | 'about';

export interface Appearance {
  mode: ThemeMode;
  color: ThemeColor;
}

export interface ModeConfig {
  display: DisplayTarget;
  audio: AudioTarget;
  steam: SteamAction;
}

export interface StepResult {
  step: 'display' | 'audio' | 'steam';
  status: StepStatus;
  message: string | null;
}

export interface ActivationResult {
  mode: ModeId;
  source: string;
  at: string;
  ok: boolean;
  steps: StepResult[];
}

export interface VolumeState {
  level: number;
  muted: boolean;
}

export interface AudioState {
  /** Role of the current default output; null = some other device. */
  output: AudioTarget | null;
  /** Whether the headphones and the TV sound output are connected. */
  headphones: boolean;
  tv: boolean;
}

export interface CommonState {
  host: string;
  activeMode: ModeId | null;
  activating: boolean;
  activatingMode: ModeId | null;
  lastResult: ActivationResult | null;
  modes: Record<ModeId, ModeConfig>;
  steam: { running: boolean; bigPicture: boolean };
  volume: VolumeState;
  audio: AudioState;
  controller: { connection: ControllerConnection; name: string | null };
  batteries: DeviceBattery[];
  appearance: Appearance;
  language: Language;
}

export interface PhoneState extends CommonState {}

export interface ControllerSettings {
  /** Whether Couch reacts to the controller at all. */
  enabled: boolean;
  onConnect: ModeChoice;
  onDisconnect: ModeChoice;
  connection: ConnectionFilter;
}

export interface SystemSettings {
  autostart: boolean;
  remoteControl: boolean;
}

export interface DeviceAssignments {
  monitorPath: string | null;
  tvPath: string | null;
  headphonesAudioId: string | null;
  tvAudioId: string | null;
}

export interface Settings {
  controller: ControllerSettings;
  system: SystemSettings;
  server: { port: number };
  devices: DeviceAssignments;
}

export interface Phone {
  id: string;
  name: string;
  pairedAt: string;
  lastSeen: string | null;
  connected: boolean;
}

export interface DeviceBattery {
  kind: 'controller' | 'headset';
  name: string;
  /** null = the device doesn't respond (off) */
  percent: number | null;
  charging: boolean;
}

export interface DesktopState extends CommonState {
  version: string;
  /** Release date (yyyy-MM-dd); null in a dev build. */
  releaseDate: string | null;
  settings: Settings;
  remote: { running: boolean; port: number | null; address: string | null; error: string | null };
  phones: Phone[];
  pairing: {
    active: boolean;
    expiresAt: string | null;
    claim: { id: string; name: string; code: string; expiresAt: string } | null;
    completedName: string | null;
  };
}

export interface Hardware {
  displays: { path: string; name: string; active: boolean; isMonitor: boolean; isTv: boolean }[];
  audio: { id: string; name: string; isDefault: boolean; isHeadphones: boolean; isTv: boolean }[];
}

export const MODE_IDS: ModeId[] = ['couch', 'desk'];

export const SETTINGS_SECTIONS: SettingsSection[] = ['general', 'look', 'controller', 'devices', 'phone', 'about'];

export const THEME_COLORS: ThemeColor[] = ['pink', 'orange', 'yellow', 'green', 'teal', 'blue', 'violet', 'coral'];
