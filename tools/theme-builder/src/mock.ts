/**
 * Falešný backend pro vývojový nástroj tools/theme-builder: podvrhne WebSocket a fetch, aby se skutečné obrazovky
 * PC i telefonu vykreslily bez běžícího Couch.exe. Leží mimo Couch.Web, do buildu aplikace se nedostane.
 */
import type { DesktopState, Hardware, Language } from '@couch/shared/types';

/** Značka nástroje; build/publish.ps1 publikaci zastaví, kdyby se objevila ve wwwroot. */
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
  controller: { connection: 'bluetooth', name: 'DualSense' },
  batteries: [
    { kind: 'controller', name: 'DualSense', percent: 64, charging: false },
    { kind: 'headset', name: 'HyperX Cloud III S', percent: 15, charging: false },
  ],
  settings: {
    controller: { onConnect: 'couch', onDisconnect: 'desk', connection: 'bluetoothOnly' },
    system: { autostart: true, remoteControl: true },
    server: { port: 47900 },
    devices: { monitorPath: 'mon', tvPath: 'tv', headphonesAudioId: 'hp', tvAudioId: 'tva' },
  },
  remote: { running: true, port: 47900, address: '192.168.1.20', error: null },
  phones: [
    { id: 'p1', name: 'iPhone', pairedAt: '2026-10-01T10:00:00Z', lastSeen: '2026-11-27T10:00:00Z', connected: true },
    { id: 'p2', name: 'Pixel 9', pairedAt: '2026-10-05T10:00:00Z', lastSeen: null, connected: false },
  ],
  pairing: { active: false, expiresAt: null, claim: null, completedName: null },
  appearance: { mode: params.get('mode') === 'light' ? 'light' : 'dark', color: 'pink' },
  // ?lang=en pro náhled v angličtině.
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
  if (method === 'POST' && path === '/api/pair/start') {
    return json({ url: 'http://192.168.1.20:47900/m/pair?t=themes-demo', shortCode: 'K7Q2XM', address: '192.168.1.20:47900', expiresAt: new Date(Date.now() + 5 * 60_000).toISOString() });
  }
  // Párování na telefonu: kód k porovnání s PC, PC zatím nepotvrdilo.
  if (method === 'GET' && path === '/api/pair/info') return json({ host: state.host, language: state.language });
  if (method === 'POST' && path === '/api/pair/claim') return json({ claimId: 'demo', secret: 'demo', code: '4821', host: state.host });
  if (method === 'POST' && path === '/api/pair/poll') return json({ status: 'pending', code: '4821', token: null });
  return json(undefined);
}

/** Varianty stavu pro náhled chybových a průběžných stavů. */
function applyScenario(v: string) {
  if (v === 'failed') {
    state.lastResult = {
      mode: 'couch',
      source: 'themes',
      at: new Date().toISOString(),
      ok: false,
      steps: [
        { step: 'display', status: 'failed', message: 'TV nereaguje na HDMI-2' },
        { step: 'audio', status: 'ok', message: null },
      ],
    };
    state.batteries = [
      { kind: 'controller', name: 'DualSense', percent: null, charging: false },
      { kind: 'headset', name: 'HyperX Cloud III S', percent: 80, charging: true },
    ];
    state.remote.error = 'Port 47900 je obsazený';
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

/** Počká, až se v DOM objeví prvek, a klikne na něj (otevření nastavení / párování pro náhled). */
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
