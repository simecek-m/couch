import { useRef, useState } from 'react';
import { Icon, PX, Segmented } from '../shared/ui';
import { BackHeader } from './chrome';

type Send = (msg: unknown) => void;

const SHORTCUTS: { combo: string; keys: string; label: string; icon: string }[] = [
  { combo: 'esc', keys: 'Esc', label: 'Zavřít, zpět', icon: PX.close },
  { combo: 'enter', keys: 'Enter', label: 'Potvrdit', icon: PX.enter },
  { combo: 'backspace', keys: 'Backspace', label: 'Smazat vlevo', icon: PX.backspace },
  { combo: 'delete', keys: 'Delete', label: 'Smazat vpravo', icon: PX.del },
  { combo: 'tab', keys: 'Tab', label: 'Další pole', icon: PX.tab },
  { combo: 'alt+tab', keys: 'Alt + Tab', label: 'Přepnout okno', icon: PX.alttab },
  { combo: 'win', keys: 'Win', label: 'Nabídka Start', icon: PX.apps },
  { combo: 'win+d', keys: 'Win + D', label: 'Plocha', icon: PX.display },
  { combo: 'alt+f4', keys: 'Alt + F4', label: 'Zavřít okno', icon: PX.closeWindow },
  { combo: 'ctrl+z', keys: 'Ctrl + Z', label: 'Vrátit zpět', icon: PX.undo },
  { combo: 'ctrl+c', keys: 'Ctrl + C', label: 'Kopírovat', icon: PX.copy },
  { combo: 'ctrl+v', keys: 'Ctrl + V', label: 'Vložit', icon: PX.paste },
];
const SPACE = { combo: 'space', keys: 'Mezerník', label: 'Pauza, přehrát', icon: PX.space };
const FKEYS = Array.from({ length: 12 }, (_, i) => `F${i + 1}`);

/**
 * Psaní: změny v textovém poli se posílají průběžně jako rozdíl proti předchozímu obsahu
 * (smazané znaky = Backspace, nové = text). Funguje i s automatickými opravami a diakritikou.
 */
export function Keyboard(props: { send: Send; onBack: () => void; offline: boolean }) {
  const { send } = props;
  const [tab, setTab] = useState<'type' | 'keys'>('type');
  const [text, setText] = useState('');
  const prev = useRef('');
  const composing = useRef(false);
  const [pressed, setPressed] = useState<string | null>(null);
  const pressTimer = useRef<number | undefined>(undefined);

  // Zkratka: poslat a krátce bliknout dlaždicí, ať je vidět, že se stisk odeslal.
  const press = (combo: string) => {
    send({ t: 'key', combo });
    setPressed(combo);
    window.clearTimeout(pressTimer.current);
    pressTimer.current = window.setTimeout(() => setPressed(null), 180);
  };

  const sync = (next: string) => {
    const old = prev.current;
    let p = 0;
    while (p < old.length && p < next.length && old[p] === next[p]) p++;
    const removed = old.length - p;
    const added = next.slice(p);
    for (let i = 0; i < removed; i++) send({ t: 'key', combo: 'backspace' });
    if (added) send({ t: 'text', s: added });
    prev.current = next;
  };

  const onChange = (value: string) => {
    setText(value);
    if (!composing.current) sync(value);
  };

  const backspace = () => {
    send({ t: 'key', combo: 'backspace' });
    const next = text.slice(0, -1);
    prev.current = next;
    setText(next);
  };

  const enter = () => {
    send({ t: 'key', combo: 'enter' });
    // Nový řádek na PC = čisté pole v telefonu, ať text neroste donekonečna.
    prev.current = '';
    setText('');
  };

  return (
    <div className="phone sub-screen" style={{ gap: 14 }}>
      <BackHeader title="Klávesnice" back="control" backLabel="Zpět na ovládání" onBack={props.onBack} offline={props.offline} />

      <div className="kb-tabs">
        <Segmented
          label="Režim klávesnice"
          options={[
            { id: 'type', label: 'Psaní' },
            { id: 'keys', label: 'Zkratky' },
          ]}
          value={tab}
          onChange={setTab}
        />
      </div>

      {tab === 'type' ? (
        <div style={{ flex: 1, display: 'flex', flexDirection: 'column', gap: 10, minHeight: 0 }}>
          <label htmlFor="pc-text" className="sr-only">
            Text pro PC
          </label>
          <textarea
            id="pc-text"
            className="kb-text"
            placeholder="Klepni a piš. Text se posílá na PC průběžně."
            value={text}
            autoCapitalize="sentences"
            onChange={(e) => onChange(e.target.value)}
            onCompositionStart={() => {
              composing.current = true;
            }}
            onCompositionEnd={(e) => {
              composing.current = false;
              sync(e.currentTarget.value);
            }}
          />
          <div className="kb-actions">
            <button type="button" className="big-btn secondary" onClick={backspace}>
              Smazat
            </button>
            <button type="button" className="big-btn primary" onClick={enter}>
              Enter
            </button>
          </div>
        </div>
      ) : (
        <div className="kb-keys">
          <span className="kb-label">Funkční klávesy</span>
          <div className="fkeys" role="group" aria-label="Funkční klávesy">
            {FKEYS.map((k) => {
              const combo = k.toLowerCase();
              return (
                <button key={k} type="button" className={`fkey${pressed === combo ? ' pressed' : ''}`} onClick={() => press(combo)}>
                  {k}
                </button>
              );
            })}
          </div>

          <span className="kb-label">Zkratky</span>
          <div className="shortcuts">
            {[...SHORTCUTS, SPACE].map((k) => (
              <button
                key={k.combo}
                type="button"
                className={`shortcut${k === SPACE ? ' wide' : ''}${pressed === k.combo ? ' pressed' : ''}`}
                onClick={() => press(k.combo)}
              >
                <span className="shortcut-icon">
                  <Icon.Key d={k.icon} />
                </span>
                <span className="shortcut-text">
                  <span className="shortcut-keys">{k.keys}</span>
                  <span className="shortcut-label">{k.label}</span>
                </span>
              </button>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
