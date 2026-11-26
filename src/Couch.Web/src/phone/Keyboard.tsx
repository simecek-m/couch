import { useRef, useState } from 'react';
import { Icon, Segmented } from '../shared/ui';
import { BackHeader } from './chrome';

type Send = (msg: unknown) => void;

const SHORTCUTS: { combo: string; keys: string; label: string }[] = [
  { combo: 'esc', keys: 'Esc', label: 'Zavřít, zpět' },
  { combo: 'enter', keys: 'Enter', label: 'Potvrdit' },
  { combo: 'tab', keys: 'Tab', label: 'Další pole' },
  { combo: 'alt+tab', keys: 'Alt + Tab', label: 'Přepnout okno' },
  { combo: 'win', keys: 'Win', label: 'Nabídka Start' },
  { combo: 'alt+f4', keys: 'Alt + F4', label: 'Zavřít okno' },
  { combo: 'win+d', keys: 'Win + D', label: 'Plocha' },
  { combo: 'ctrl+v', keys: 'Ctrl + V', label: 'Vložit' },
  { combo: 'f11', keys: 'F11', label: 'Celá obrazovka' },
  { combo: 'space', keys: 'Mezerník', label: 'Pauza, přehrát' },
];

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
              <Icon.Backspace /> Smazat
            </button>
            <button type="button" className="big-btn primary" onClick={enter}>
              Enter
            </button>
          </div>
        </div>
      ) : (
        <div className="shortcuts">
          {SHORTCUTS.map((k) => (
            <button key={k.combo} type="button" className="shortcut" onClick={() => send({ t: 'key', combo: k.combo })}>
              <span className="mono" style={{ fontSize: 15, fontWeight: 600 }}>
                {k.keys}
              </span>
              <span className="muted" style={{ fontSize: 12 }}>
                {k.label}
              </span>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
