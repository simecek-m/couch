/**
 * Fake backend for the dev tool tools/theme-builder: stubs WebSocket and fetch so the real PC and phone
 * screens render without a running Couch.exe. It lives outside Couch.Web and never reaches the app build.
 */
import type { DesktopState, Hardware, Language } from '@couch/shared/types';

/** Tool marker; build/publish.ps1 stops the publish if it shows up in wwwroot. */
export const TOOL_MARKER = 'couch-theme-builder';

const params = new URLSearchParams(location.search);

const state: DesktopState = {
  host: 'HERNI-PC',
  version: '0.0.0-themes',
  releaseDate: '2026-11-28',
  activeMode: 'couch',
  activating: false,
  activatingMode: null,
  lastResult: null,
  modes: {
    couch: { display: 'tv', audio: 'tv', steam: 'bigPicture' },
    desk: { display: 'monitor', audio: 'headphones', steam: 'keep' },
  },
  steam: { running: true, bigPicture: true },
  volume: { level: 42, muted: false },
  audio: { output: 'headphones', headphones: true, tv: true },
  controller: { connection: 'bluetooth', name: 'DualSense' },
  devices: [
    { id: 'dualsense/controller', plugin: 'dualsense', kind: 'controller', name: 'DualSense', connection: 'bluetooth', battery: { percent: 64, charging: false } },
    { id: 'hyperx/cloud3s', plugin: 'hyperx', kind: 'headset', name: 'HyperX Cloud III S', connection: 'wireless', battery: { percent: 15, charging: false } },
  ],
  settings: {
    controller: { enabled: true, onConnect: 'couch', onDisconnect: 'desk', connection: 'bluetoothOnly' },
    system: { autostart: true, remoteControl: true },
    server: { port: 47900 },
    devices: { monitorPath: 'mon', tvPath: 'tv', headphonesAudioId: 'hp', tvAudioId: 'tva' },
    plugins: { enabled: ['flydigi'], disabled: [] },
  },
  plugins: {
    directory: String.raw`C:\Users\you\AppData\Roaming\Couch\plugins`,
    list: [
      { id: 'hyperx', name: 'HyperX Cloud III S Wireless', version: '1.0.0', description: 'The headset through its USB dongle: on or off and battery.', author: null, folder: null, builtIn: true, kinds: ['headset'], enabled: true, loaded: true, error: null },
      { id: 'dualsense', name: 'Sony DualSense', version: '1.0.0', description: 'DualSense and DualSense Edge over USB or Bluetooth: connection and battery.', author: null, folder: null, builtIn: true, kinds: ['controller'], enabled: true, loaded: true, error: null },
      { id: 'flydigi', name: 'Flydigi Vader 4', version: '0.3.1', description: 'Flydigi controllers through the 2.4 GHz dongle: connection and battery.', author: null, folder: 'u/Flydigi', builtIn: false, kinds: ['controller'], enabled: true, loaded: true, error: null },
      { id: 'mymouse', name: 'Vendor MyMouse', version: '0.2.0', description: 'Battery of a wireless mouse.', author: null, folder: 'u/MyMouse', builtIn: false, kinds: ['mouse'], enabled: false, loaded: false, error: null },
    ],
  },
  remote: { running: true, port: 47900, address: '192.168.1.20', error: null },
  phones: [
    { id: 'p1', name: 'iPhone', pairedAt: '2026-10-01T10:00:00Z', lastSeen: '2026-11-27T10:00:00Z', connected: true },
    { id: 'p2', name: 'Pixel 9', pairedAt: '2026-10-05T10:00:00Z', lastSeen: null, connected: false },
  ],
  pairing: { active: false, expiresAt: null, claim: null, completedName: null },
  appearance: { mode: params.get('mode') === 'light' ? 'light' : 'dark', color: 'pink' },
  // ?lang=en for an English preview.
  language: params.get('lang') === 'en' ? 'en' : 'cs',
};

const hardware: Hardware = {
  displays: [
    { path: 'mon', name: 'DELL U2723QE', active: true, isMonitor: true, isTv: false },
    { path: 'tv', name: 'LG OLED C3', active: true, isMonitor: false, isTv: true },
  ],
  audio: [
    { id: 'hp', name: 'HyperX Cloud III S Wireless', isDefault: false, isHeadphones: true, isTv: false },
    { id: 'tva', name: 'LG TV (HDMI)', isDefault: true, isHeadphones: false, isTv: true },
  ],
};

const sockets = new Set<FakeWebSocket>();
const broadcast = () => sockets.forEach((s) => s.push());

class FakeWebSocket {
  static readonly CONNECTING = 0;
  static readonly OPEN = 1;
  static readonly CLOSING = 2;
  static readonly CLOSED = 3;
  readyState = 0;
  onopen: ((e: Event) => void) | null = null;
  onmessage: ((e: MessageEvent) => void) | null = null;
  onclose: ((e: CloseEvent) => void) | null = null;
  onerror: ((e: Event) => void) | null = null;

  constructor(_url: string) {
    setTimeout(() => {
      this.readyState = 1;
      sockets.add(this);
      this.onopen?.(new Event('open'));
    });
  }
  send(data: string) {
    if (JSON.parse(data).t === 'auth') this.push();
  }
  push() {
    this.onmessage?.(new MessageEvent('message', { data: JSON.stringify({ t: 'state', state }) }));
  }
  close() {
    this.readyState = 3;
    sockets.delete(this);
  }
}

const json = (body: unknown, status = 200) => new Response(body === undefined ? null : JSON.stringify(body), { status: body === undefined ? 204 : status });

async function handle(method: string, path: string, body: any): Promise<Response> {
  let m: RegExpMatchArray | null;
  if (method === 'GET' && path === '/api/hardware') return json(hardware);
  if (method === 'POST' && path === '/api/logs/open') return new Response(null, { status: 204 });
  if (method === 'POST' && path.startsWith('/api/plugins/')) return new Response(null, { status: 204 });
  if (method === 'PUT' && (m = path.match(/^\/api\/modes\/(\w+)$/))) {
    state.modes[m[1] as 'couch'] = body;
    broadcast();
    return json(undefined);
  }
  if (method === 'POST' && (m = path.match(/^\/api\/modes\/(\w+)\/activate$/))) {
    const id = m[1] as 'couch' | 'desk';
    Object.assign(state, { activating: true, activatingMode: id });
    broadcast();
    setTimeout(() => {
      Object.assign(state, {
        activating: false,
        activatingMode: null,
        activeMode: id,
        lastResult: { mode: id, source: 'themes', at: new Date().toISOString(), ok: true, steps: [] },
      });
      broadcast();
    }, 1200);
    return json(undefined);
  }
  if (method === 'PUT' && path === '/api/settings') {
    const { appearance, language, ...rest } = body as { appearance?: DesktopState['appearance']; language?: Language };
    if (appearance) state.appearance = appearance;
    if (language) state.language = language;
    state.settings = { ...state.settings, ...rest };
    broadcast();
    return json(undefined);
  }
  if (method === 'PUT' && path === '/api/volume') {
    state.volume = { ...state.volume, ...body };
    broadcast();
    return json(undefined);
  }
  if (method === 'PUT' && path === '/api/audio/output') {
    state.audio = { ...state.audio, output: (body as { target: DesktopState['audio']['output'] }).target };
    broadcast();
    return new Response(null, { status: 204 });
  }
  if (method === 'POST' && path === '/api/pair/start') {
    return json({ url: 'http://192.168.1.20:47900/m/pair?t=themes-demo', shortCode: 'K7Q2XM', address: '192.168.1.20:47900', expiresAt: new Date(Date.now() + 5 * 60_000).toISOString() });
  }
  // Pairing on the phone: a code to compare with the PC, not confirmed on the PC yet.
  if (method === 'GET' && path === '/api/pair/info') return json({ host: state.host, language: state.language });
  if (method === 'POST' && path === '/api/pair/claim') return json({ claimId: 'demo', secret: 'demo', code: '4821', host: state.host });
  if (method === 'POST' && path === '/api/pair/poll') return json({ status: 'pending', code: '4821', token: null });
  return json(undefined);
}

/** State variants for previewing error and in-progress states. */
function applyScenario(v: string) {
  // Messages from the PC come in the chosen language, as from the real Couch.exe.
  const en = state.language === 'en';
  if (v === 'failed') {
    state.lastResult = {
      mode: 'couch',
      source: 'themes',
      at: new Date().toISOString(),
      ok: false,
      steps: [
        { step: 'display', status: 'failed', message: en ? 'TV does not respond on HDMI-2' : 'TV nereaguje na HDMI-2' },
        { step: 'audio', status: 'ok', message: null },
      ],
    };
    state.devices = [
      { id: 'dualsense/controller', plugin: 'dualsense', kind: 'controller', name: 'DualSense', connection: 'bluetooth', battery: { percent: null, charging: false } },
      { id: 'hyperx/cloud3s', plugin: 'hyperx', kind: 'headset', name: 'HyperX Cloud III S', connection: 'wireless', battery: { percent: 80, charging: true } },
    ];
    state.remote.error = en ? 'Port 47900 is in use' : 'Port 47900 je obsazený';
  }
  if (v === 'busy') {
    Object.assign(state, { activating: true, activatingMode: 'couch', activeMode: 'desk' });
    state.volume.muted = true;
  }
}

export function installMock(opts: { paired?: boolean } = {}) {
  applyScenario(view());
  if (opts.paired ?? true) window.__COUCH__ = { token: TOOL_MARKER };
  (window as unknown as { WebSocket: unknown }).WebSocket = FakeWebSocket;
  window.fetch = async (input, init) => {
    const url = new URL(typeof input === 'string' ? input : input instanceof URL ? input.href : input.url, location.href);
    const body = typeof init?.body === 'string' ? JSON.parse(init.body) : undefined;
    return handle((init?.method ?? 'GET').toUpperCase(), url.pathname, body);
  };
}

/** Waits for an element to appear in the DOM and clicks it (opening settings / pairing for a preview). */
export function clickWhenReady(match: (el: HTMLElement) => boolean, then?: () => void) {
  const t = window.setInterval(() => {
    const el = [...document.querySelectorAll<HTMLElement>('button')].find(match);
    if (el) {
      window.clearInterval(t);
      el.click();
      then?.();
    }
  }, 50);
}

export const view = () => new URLSearchParams(location.search).get('view') ?? '';
