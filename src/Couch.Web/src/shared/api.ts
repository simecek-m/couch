import { useEffect, useRef, useState } from 'react';

declare global {
  interface Window {
    __COUCH__?: { token: string };
  }
}

const PHONE_TOKEN_KEY = 'couch.token';
const PHONE_COOKIE = 'couch_token';

/** Token, kterým se klient prokazuje serveru. Desktop ho dostane od Hostu přes WebView2, telefon z párování. */
export function getToken(): string | null {
  if (window.__COUCH__?.token) return window.__COUCH__.token;
  // Vývoj: /app otevřené v běžném prohlížeči s #token=… (Host spuštěný s COUCH_DEV_TOKEN).
  if (location.pathname.startsWith('/app')) {
    const m = location.hash.match(/token=([0-9A-Za-z_-]{16,})/);
    if (m) {
      window.__COUCH__ = { token: m[1] };
      history.replaceState(null, '', location.pathname);
      return m[1];
    }
    return null;
  }
  try {
    const t = localStorage.getItem(PHONE_TOKEN_KEY);
    if (t) return t;
  } catch {
    /* soukromý režim */
  }
  // iOS má u webové aplikace na ploše oddělené úložiště od Safari; cookie se při přidání na plochu přenáší.
  const m = document.cookie.match(new RegExp(`(?:^|; )${PHONE_COOKIE}=([^;]+)`));
  return m ? decodeURIComponent(m[1]) : null;
}

export function savePhoneToken(token: string) {
  try {
    localStorage.setItem(PHONE_TOKEN_KEY, token);
  } catch {
    /* soukromý režim */
  }
  document.cookie = `${PHONE_COOKIE}=${encodeURIComponent(token)}; path=/; max-age=${60 * 60 * 24 * 3650}; SameSite=Strict`;
}

export function clearPhoneToken() {
  try {
    localStorage.removeItem(PHONE_TOKEN_KEY);
  } catch {
    /* soukromý režim */
  }
  document.cookie = `${PHONE_COOKIE}=; path=/; max-age=0; SameSite=Strict`;
}

export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
  ) {
    super(message);
  }
}

export async function api<T = unknown>(method: string, path: string, body?: unknown, auth = true): Promise<T> {
  const headers: Record<string, string> = {};
  const token = auth ? getToken() : null;
  if (token) headers.Authorization = `Bearer ${token}`;
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  const res = await fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  if (!res.ok) {
    let msg = res.statusText;
    try {
      const j = await res.json();
      if (j?.error) msg = j.error;
    } catch {
      /* bez těla */
    }
    throw new ApiError(res.status, msg);
  }
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export type Connection = 'connecting' | 'open' | 'closed' | 'unauthorized';

/**
 * Živý stav ze serveru přes WebSocket. Spojení se po výpadku samo obnoví (zamčený telefon, Wi-Fi).
 * Vrací i funkci send pro zprávy vstupu (myš, klávesnice).
 */
export function useLiveState<T>() {
  const [state, setState] = useState<T | null>(null);
  const [connection, setConnection] = useState<Connection>('connecting');
  const wsRef = useRef<WebSocket | null>(null);

  useEffect(() => {
    let stopped = false;
    let retry = 0;
    let timer: number | undefined;

    const connect = () => {
      if (stopped) return;
      const token = getToken();
      if (!token) {
        setConnection('unauthorized');
        return;
      }
      setConnection('connecting');
      const ws = new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws`);
      wsRef.current = ws;
      ws.onopen = () => ws.send(JSON.stringify({ t: 'auth', token }));
      ws.onmessage = (e) => {
        const msg = JSON.parse(e.data);
        if (msg.t === 'state') {
          retry = 0;
          setState(msg.state as T);
          setConnection('open');
        }
      };
      ws.onclose = (e) => {
        if (wsRef.current === ws) wsRef.current = null;
        if (stopped) return;
        if (e.code === 4401) {
          setConnection('unauthorized');
          return;
        }
        setConnection('closed');
        retry = Math.min(retry + 1, 6);
        timer = window.setTimeout(connect, 300 * 2 ** retry);
      };
    };

    // Po návratu do aplikace (odemčení telefonu) se připojit hned, ne až po vypršení čekání.
    const onVisible = () => {
      if (document.visibilityState === 'visible' && !wsRef.current) {
        window.clearTimeout(timer);
        retry = 0;
        connect();
      }
    };
    document.addEventListener('visibilitychange', onVisible);
    connect();

    return () => {
      stopped = true;
      window.clearTimeout(timer);
      document.removeEventListener('visibilitychange', onVisible);
      wsRef.current?.close();
    };
  }, []);

  const send = (msg: unknown) => {
    const ws = wsRef.current;
    if (ws && ws.readyState === WebSocket.OPEN) ws.send(JSON.stringify(msg));
  };

  return { state, setState, connection, send };
}
