import { useEffect, useRef, useState } from 'react';
import { api, ApiError, savePhoneToken } from '../shared/api';
import { Icon } from '../shared/ui';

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

/** Párování na telefonu: jméno → kód k porovnání s PC → hotovo. */
export function Pair() {
  const [key] = useState(() => new URLSearchParams(location.search).get('t') ?? '');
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
          setError('Párování vypršelo. Otevři ho na PC znovu a naskenuj nový kód.');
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
    if (!key) {
      setError('Chybí párovací kód. Naskenuj QR kód z Couche na PC.');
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
      <div className="brand">
        <span className="brand-dot" style={{ width: 12, height: 12 }} />
        <span className="logo" style={{ fontSize: 24 }}>
          couch
        </span>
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
            <h1 className="display pair-title">Spárovat s {host}</h1>
            <span className="muted" style={{ lineHeight: 1.5 }}>
              Tímto telefonem pak půjde přepínat módy a ovládat PC.
            </span>
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            <label htmlFor="device-name" className="muted" style={{ fontSize: 13 }}>
              Jak se jmenuje tento telefon?
            </label>
            <input id="device-name" className="text-input" type="text" value={name} maxLength={40} onChange={(e) => setName(e.target.value)} autoComplete="off" />
            <span style={{ fontSize: 12, color: 'var(--faint)' }}>Uvidíš ho pod tímto jménem v Couchi na PC.</span>
          </div>
          {error && (
            <div className="notice error" role="alert">
              <strong>{error}</strong>
            </div>
          )}
          <div style={{ flex: 1 }} />
          <button type="submit" className="big-btn primary" disabled={busy || !name.trim()}>
            {busy && <span className="spinner" />}
            Spárovat
          </button>
        </form>
      )}

      {step === 'wait' && (
        <div className="pair-step centered">
          <span className="muted">Potvrď párování na PC</span>
          <span className="display wait-code">{code}</span>
          <span className="muted" style={{ lineHeight: 1.5, maxWidth: 280 }}>
            Na obrazovce PC musí být stejný kód. Pak klikni na Povolit.
          </span>
          <span className="spinner" style={{ color: 'var(--muted)', marginTop: 12 }} aria-label="Čekám na PC" />
        </div>
      )}

      {step === 'done' && (
        <div className="pair-step centered">
          <span className="done-badge big">
            <Icon.Check size={34} />
          </span>
          <span className="display" style={{ fontSize: 30, letterSpacing: '-0.03em' }}>
            Spárováno
          </span>
          <span className="muted" style={{ lineHeight: 1.5, maxWidth: 290 }}>
            {isIos()
              ? 'Přidej si Couch na plochu: Sdílet → Přidat na plochu. Příště se otevře rovnou.'
              : 'Přidej si Couch na plochu: menu prohlížeče → Přidat na plochu. Příště se otevře rovnou.'}
          </span>
          <a href="/m/" className="big-btn secondary" style={{ marginTop: 12, padding: '0 32px' }}>
            Pokračovat
          </a>
        </div>
      )}
    </div>
  );
}
