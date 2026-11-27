import { useCallback, useEffect, useRef, useState } from 'react';
import QRCode from 'qrcode';
import { api } from '../shared/api';
import type { DesktopState } from '../shared/types';
import { Icon } from '../shared/ui';

interface Started {
  url: string;
  shortCode: string;
  address: string;
  expiresAt: string;
}

type Step = 'qr' | 'confirm' | 'done';

/** Párování telefonu na PC: QR kód → potvrzení kódu → hotovo. Krok se odvozuje ze stavu serveru. */
export function PairDialog(props: { state: DesktopState; onClose: () => void }) {
  const { state, onClose } = props;
  const [started, setStarted] = useState<Started | null>(null);
  const [qr, setQr] = useState<string>('');
  const [error, setError] = useState<string | null>(null);
  const [now, setNow] = useState(() => Date.now());
  const closeRef = useRef<HTMLButtonElement>(null);
  const doneRef = useRef(false);

  const start = useCallback(async () => {
    try {
      setError(null);
      const s = await api<Started>('POST', '/api/pair/start');
      setStarted(s);
      setQr(await QRCode.toString(s.url, { type: 'svg', margin: 0, errorCorrectionLevel: 'M', color: { dark: '#08090B', light: '#F2F3F4' } }));
    } catch (e) {
      setError((e as Error).message);
    }
  }, []);

  useEffect(() => {
    start();
    closeRef.current?.focus();
  }, [start]);

  useEffect(() => {
    const t = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(t);
  }, []);

  const claim = state.pairing.claim;
  const completed = state.pairing.completedName;
  const step: Step = completed ? 'done' : claim ? 'confirm' : 'qr';
  doneRef.current = step === 'done';

  const close = useCallback(() => {
    if (!doneRef.current) api('POST', '/api/pair/cancel').catch(() => {});
    onClose();
  }, [onClose]);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') close();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [close]);

  const remaining = started ? Math.max(0, Math.round((Date.parse(started.expiresAt) - now) / 1000)) : 0;
  const expired = step === 'qr' && started !== null && remaining === 0;

  const approve = () => claim && api('POST', `/api/pair/${claim.id}/approve`).catch((e) => setError((e as Error).message));
  const reject = async () => {
    if (!claim) return;
    await api('POST', `/api/pair/${claim.id}/reject`).catch(() => {});
    // Klíč z QR už je použitý: připravit nový.
    start();
  };

  const steps: { id: Step; label: string }[] = [
    { id: 'qr', label: '1 · Naskenovat' },
    { id: 'confirm', label: '2 · Potvrdit' },
    { id: 'done', label: '3 · Hotovo' },
  ];
  const idx = steps.findIndex((s) => s.id === step);

  return (
    <div className="scrim center" onMouseDown={(e) => e.target === e.currentTarget && close()}>
      <div role="dialog" aria-modal="true" aria-labelledby="pair-title" className="pair">
        <div className="pair-head">
          <h2 id="pair-title" className="display">
            Spárovat telefon
          </h2>
          <button ref={closeRef} type="button" className="icon-btn raised" aria-label="Zavřít" onClick={close}>
            <Icon.Close />
          </button>
        </div>

        <ol className="pair-steps" aria-label="Kroky párování">
          {steps.map((s, i) => (
            <li key={s.id} aria-current={s.id === step ? 'step' : undefined} className={i <= idx ? 'on' : ''}>
              <span className="bar" />
              <span>{s.label}</span>
            </li>
          ))}
        </ol>

        {error && (
          <div className="notice error" role="alert">
            <strong>{error}</strong>
          </div>
        )}

        {step === 'qr' && (
          <div className="pair-body qr">
            <div className="qr-box" aria-label="QR kód pro spárování" role="img">
              {expired ? (
                <button type="button" className="btn btn-primary" onClick={start}>
                  Nový kód
                </button>
              ) : qr ? (
                <span dangerouslySetInnerHTML={{ __html: qr }} />
              ) : (
                <span className="spinner" style={{ color: '#08090B' }} />
              )}
            </div>
            <div className="qr-text">
              <span style={{ fontSize: 16, fontWeight: 500, lineHeight: 1.45 }}>Naskenuj kód fotoaparátem telefonu.</span>
              <span className="hint" style={{ fontSize: 13 }}>
                Telefon musí být na stejné Wi-Fi jako PC. Kód platí 2 minuty a jde použít jen jednou.
              </span>
              {started && !expired && (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 4, paddingTop: 6 }}>
                  <span className="hint">Nebo v aplikaci Couch na ploše telefonu zadej kód</span>
                  <span className="display short-code" aria-label={`Kód ${started.shortCode.split('').join(' ')}`}>
                    {started.shortCode}
                  </span>
                </div>
              )}
              {started && (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                  <span className="hint">Nebo otevři v telefonu</span>
                  <span className="mono url">{started.url.replace(/^http:\/\//, '')}</span>
                </div>
              )}
              {started && (
                <span style={{ fontSize: 12, color: 'var(--faint)' }}>
                  {expired ? 'Platnost kódu vypršela.' : `Platnost vyprší za ${Math.floor(remaining / 60)}:${String(remaining % 60).padStart(2, '0')}`}
                </span>
              )}
            </div>
          </div>
        )}

        {step === 'confirm' && claim && (
          <div className="pair-body confirm">
            <span style={{ fontSize: 16, lineHeight: 1.45 }}>
              <strong style={{ fontWeight: 600 }}>{claim.name}</strong> chce ovládat tento počítač.
            </span>
            <div className="code-box">
              <span className="hint">Zkontroluj, že telefon ukazuje stejný kód</span>
              <span className="display code">{claim.code}</span>
            </div>
            <span className="hint" style={{ fontSize: 13 }}>
              Spárovaný telefon může přepínat presety, měnit hlasitost a ovládat myš a klávesnici.
            </span>
            <div className="pair-actions">
              <button type="button" className="btn btn-primary btn-square" onClick={approve}>
                Povolit
              </button>
              <button type="button" className="btn btn-ghost btn-square" onClick={reject}>
                Odmítnout
              </button>
            </div>
          </div>
        )}

        {step === 'done' && (
          <div className="pair-body done">
            <span className="done-badge">
              <Icon.Check />
            </span>
            <span className="display" style={{ fontSize: 26, letterSpacing: '-0.02em' }}>
              {completed} je spárovaný
            </span>
            <span className="hint" style={{ fontSize: 13 }}>
              Najdeš ho v Nastavení → Systém → Spárované telefony, kde ho můžeš kdykoli odebrat.
            </span>
            <button type="button" className="btn btn-ghost btn-square" style={{ marginTop: 8, background: 'var(--raised)' }} onClick={close}>
              Hotovo
            </button>
          </div>
        )}
      </div>
    </div>
  );
}
