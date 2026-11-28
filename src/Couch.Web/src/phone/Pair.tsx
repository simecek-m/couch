import { useEffect, useRef, useState } from 'react';
import { api, ApiError, savePhoneToken } from '../shared/api';
import { setLanguage, useT, type Dict } from '../shared/i18n';
import type { Language } from '../shared/types';
import { Icon, Logo, Spinner } from '../shared/ui';

type Step = 'name' | 'wait' | 'done';

function guessName(t: Dict) {
  const ua = navigator.userAgent;
  if (/iPhone/.test(ua)) return 'iPhone';
  if (/iPad/.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1)) return 'iPad';
  const android = ua.match(/Android[^;]*;\s*([^;)]+?)(?:\s+Build|\))/);
  if (android && android[1] && !/^(K|wv)$/.test(android[1].trim())) return android[1].trim();
  if (/Android/.test(ua)) return 'Android';
  return t.defaultPhoneName;
}

function isIos() {
  return /iPhone|iPad/.test(navigator.userAgent) || (/Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1);
}

/** Runs as a home-screen app (PWA), not in the browser. On iOS such an app has its own storage. */
export function isStandalone() {
  return window.matchMedia?.('(display-mode: standalone)').matches || (navigator as { standalone?: boolean }).standalone === true;
}

/** Pairing key from the QR in the address. */
export function urlPairKey() {
  return new URLSearchParams(location.search).get('t') ?? '';
}

const SHORT_CODE_LENGTH = 6;

function normalizeCode(v: string) {
  return v.replace(/[^0-9a-z]/gi, '').toUpperCase();
}

/**
 * Pairing on the phone: (code from the PC) + name → code to compare with the PC → done.
 * The key comes from the QR in the address; without it (home-screen app) the short code from the PC is typed in.
 */
export function Pair() {
  const t = useT();
  const [qrKey] = useState(urlPairKey);
  const manual = !qrKey;
  const [shortCode, setShortCode] = useState('');
  const [step, setStep] = useState<Step>('name');
  const [name, setName] = useState(() => guessName(t));
  const [host, setHost] = useState<string>('PC');
  const [code, setCode] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const claimRef = useRef<{ claimId: string; secret: string } | null>(null);

  useEffect(() => {
    api<{ host: string; language?: Language }>('GET', '/api/pair/info', undefined, false)
      .then((r) => {
        setHost(r.host);
        if (r.language) setLanguage(r.language);
      })
      .catch(() => {});
    // Don't leave the QR key in the browser history.
    history.replaceState(null, '', '/m/pair');
  }, []);

  // Waiting for Allow on the PC.
  useEffect(() => {
    if (step !== 'wait') return;
    let stopped = false;
    const poll = async () => {
      const c = claimRef.current;
      if (!c || stopped) return;
      try {
        const r = await api<{ status: string; token: string | null }>('POST', '/api/pair/poll', c, false);
        if (stopped) return;
        if (r.status === 'approved' && r.token) {
          savePhoneToken(r.token);
          setStep('done');
          return;
        }
        if (r.status === 'rejected') {
          setError(t.pairRejected);
          setStep('name');
          return;
        }
        if (r.status === 'expired' || r.status === 'unknown') {
          setError(t.pairExpired);
          setStep('name');
          return;
        }
      } catch {
        /* network outage: try again */
      }
      window.setTimeout(poll, 1000);
    };
    poll();
    return () => {
      stopped = true;
    };
  }, [step]);

  const claim = async () => {
    const key = manual ? normalizeCode(shortCode) : qrKey;
    if (manual && key.length !== SHORT_CODE_LENGTH) {
      setError(t.enterShortCode);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const r = await api<{ claimId: string; secret: string; code: string; host: string }>('POST', '/api/pair/claim', { key, name }, false);
      claimRef.current = { claimId: r.claimId, secret: r.secret };
      setCode(r.code);
      setHost(r.host);
      setStep('wait');
    } catch (e) {
      setError(e instanceof ApiError ? e.message : t.pcUnreachableWifi);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="phone pair-screen">
      <div className="brand" style={{ gap: 10 }}>
        <Logo size={15} markSize={22} shadow={2} />
      </div>

      {step === 'name' && (
        <form
          className="pair-step"
          onSubmit={(e) => {
            e.preventDefault();
            claim();
          }}
        >
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            <h1 className="pair-title">{t.pairWith(host)}</h1>
            <span className="muted" style={{ lineHeight: 1.5 }}>
              {t.pairIntro}
            </span>
          </div>
          {manual && (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
              <label htmlFor="pair-code" className="muted" style={{ fontSize: 13 }}>
                {t.codeFromPc}
              </label>
              <input
                id="pair-code"
                className="text-input mono code-input"
                type="text"
                value={shortCode}
                maxLength={12}
                placeholder="K7M-4QX"
                onChange={(e) => setShortCode(e.target.value.toUpperCase())}
                autoComplete="one-time-code"
                autoCapitalize="characters"
                autoCorrect="off"
                spellCheck={false}
                autoFocus
              />
              <span className="hint">{t.whereOnPc}</span>
            </div>
          )}
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            <label htmlFor="device-name" className="muted" style={{ fontSize: 13 }}>
              {t.phoneNameQuestion}
            </label>
            <input id="device-name" className="text-input" type="text" value={name} maxLength={40} onChange={(e) => setName(e.target.value)} autoComplete="off" />
            <span className="hint">{t.phoneNameHint}</span>
          </div>
          {error && (
            <div className="notice error" role="alert">
              <strong>{error}</strong>
            </div>
          )}
          <div style={{ flex: 1 }} />
          <button type="submit" className="big-btn primary" disabled={busy || !name.trim() || (manual && !shortCode.trim())}>
            {busy && <Spinner />}
            {t.pair}
          </button>
        </form>
      )}

      {step === 'wait' && (
        <div className="pair-step centered">
          <span className="muted">{t.confirmOnPc}</span>
          <span className="pixel wait-code">{code}</span>
          <span className="muted" style={{ lineHeight: 1.5, maxWidth: 280 }}>
            {t.sameCodeOnPc}
          </span>
          <Spinner label={t.waitingForPc} style={{ color: 'var(--muted)', marginTop: 12 }} />
        </div>
      )}

      {step === 'done' && (
        <div className="pair-step centered">
          <span className="done-badge">
            <Icon.Check />
          </span>
          <span style={{ fontSize: 28, fontWeight: 700, letterSpacing: '-0.02em' }}>
            {t.paired}
          </span>
          <span className="muted" style={{ lineHeight: 1.5, maxWidth: 290 }}>
            {isStandalone() ? t.rememberedStandalone : isIos() ? t.addToHomeIos : t.addToHomeAndroid}
          </span>
          <a href="/m/" className="big-btn quiet" style={{ marginTop: 12, padding: '0 32px' }}>
            {t.continue}
          </a>
        </div>
      )}
    </div>
  );
}
