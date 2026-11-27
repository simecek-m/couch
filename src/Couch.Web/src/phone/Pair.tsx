import { useEffect, useRef, useState } from 'react';
import { api, ApiError, savePhoneToken } from '../shared/api';
import { Icon, Logo, Spinner } from '../shared/ui';

type Step = 'name' | 'wait' | 'done';

function guessName() {
  const ua = navigator.userAgent;
  if (/iPhone/.test(ua)) return 'iPhone';
  if (/iPad/.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1)) return 'iPad';
  const android = ua.match(/Android[^;]*;\s*([^;)]+?)(?:\s+Build|\))/);
  if (android && android[1] && !/^(K|wv)$/.test(android[1].trim())) return android[1].trim();
  if (/Android/.test(ua)) return 'Android';
  return 'Telefon';
}

function isIos() {
  return /iPhone|iPad/.test(navigator.userAgent) || (/Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1);
}

/** Běží jako aplikace z plochy (PWA), ne v prohlížeči. Na iOS má taková aplikace vlastní úložiště. */
export function isStandalone() {
  return window.matchMedia?.('(display-mode: standalone)').matches || (navigator as { standalone?: boolean }).standalone === true;
}

/** Párovací klíč z QR v adrese. */
export function urlPairKey() {
  return new URLSearchParams(location.search).get('t') ?? '';
}

const SHORT_CODE_LENGTH = 6;

function normalizeCode(v: string) {
  return v.replace(/[^0-9a-z]/gi, '').toUpperCase();
}

/**
 * Párování na telefonu: (kód z PC) + jméno → kód k porovnání s PC → hotovo.
 * Klíč přijde z QR v adrese; bez něj (aplikace na ploše) se opisuje krátký kód z PC.
 */
export function Pair() {
  const [qrKey] = useState(urlPairKey);
  const manual = !qrKey;
  const [shortCode, setShortCode] = useState('');
  const [step, setStep] = useState<Step>('name');
  const [name, setName] = useState(guessName);
  const [host, setHost] = useState<string>('PC');
  const [code, setCode] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const claimRef = useRef<{ claimId: string; secret: string } | null>(null);

  useEffect(() => {
    api<{ host: string }>('GET', '/api/pair/info', undefined, false)
      .then((r) => setHost(r.host))
      .catch(() => {});
    // Klíč z QR nenechávat v historii prohlížeče.
    history.replaceState(null, '', '/m/pair');
  }, []);

  // Čekání na Povolit na PC.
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
          setError('Párování bylo na PC odmítnuto.');
          setStep('name');
          return;
        }
        if (r.status === 'expired' || r.status === 'unknown') {
          setError('Párování vypršelo. Otevři ho na PC znovu a použij nový kód.');
          setStep('name');
          return;
        }
      } catch {
        /* výpadek sítě: zkusit znovu */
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
      setError('Zadej šestimístný kód, který ukazuje Couch na PC.');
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
      setError(e instanceof ApiError ? e.message : 'PC je nedostupné. Je telefon na stejné Wi-Fi?');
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
            <h1 className="pair-title">Spárovat s {host}</h1>
            <span className="muted" style={{ lineHeight: 1.5 }}>
              Tímto telefonem pak půjde přepínat presety a ovládat PC.
            </span>
          </div>
          {manual && (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
              <label htmlFor="pair-code" className="muted" style={{ fontSize: 13 }}>
                Kód z PC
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
              <span className="hint">Na PC: Couch → Nastavení → Ovládání z telefonu → Spárovat telefon.</span>
            </div>
          )}
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            <label htmlFor="device-name" className="muted" style={{ fontSize: 13 }}>
              Jak se jmenuje tento telefon?
            </label>
            <input id="device-name" className="text-input" type="text" value={name} maxLength={40} onChange={(e) => setName(e.target.value)} autoComplete="off" />
            <span className="hint">Uvidíš ho pod tímto jménem v Couchi na PC.</span>
          </div>
          {error && (
            <div className="notice error" role="alert">
              <strong>{error}</strong>
            </div>
          )}
          <div style={{ flex: 1 }} />
          <button type="submit" className="big-btn primary" disabled={busy || !name.trim() || (manual && !shortCode.trim())}>
            {busy && <Spinner />}
            Spárovat
          </button>
        </form>
      )}

      {step === 'wait' && (
        <div className="pair-step centered">
          <span className="muted">Potvrď párování na PC</span>
          <span className="pixel wait-code">{code}</span>
          <span className="muted" style={{ lineHeight: 1.5, maxWidth: 280 }}>
            Na obrazovce PC musí být stejný kód. Pak klikni na Povolit.
          </span>
          <Spinner label="Čekám na PC" style={{ color: 'var(--muted)', marginTop: 12 }} />
        </div>
      )}

      {step === 'done' && (
        <div className="pair-step centered">
          <span className="done-badge">
            <Icon.Check />
          </span>
          <span style={{ fontSize: 28, fontWeight: 700, letterSpacing: '-0.02em' }}>
            Spárováno
          </span>
          <span className="muted" style={{ lineHeight: 1.5, maxWidth: 290 }}>
            {isStandalone()
              ? 'Couch si tento telefon pamatuje.'
              : isIos()
                ? 'Chceš Couch jako aplikaci na ploše? Sdílet → Přidat na plochu. Aplikace na ploše má na iPhonu vlastní úložiště, proto ji po otevření spáruj ještě jednou zadáním kódu z PC.'
                : 'Přidej si Couch na plochu: menu prohlížeče → Přidat na plochu. Příště se otevře rovnou.'}
          </span>
          <a href="/m/" className="big-btn quiet" style={{ marginTop: 12, padding: '0 32px' }}>
            Pokračovat
          </a>
        </div>
      )}
    </div>
  );
}
