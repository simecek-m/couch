import { useRef, useState } from 'react';
import { useT } from '../shared/i18n';
import { Icon, PX, Segmented } from '../shared/ui';
import { BackHeader } from './chrome';

type Send = (msg: unknown) => void;

/** The shortcut label is in the dictionary by combo (i18n shortcutLabels). */
const SHORTCUTS: { combo: string; keys: string; icon: string }[] = [
  { combo: 'esc', keys: 'Esc', icon: PX.close },
  { combo: 'enter', keys: 'Enter', icon: PX.enter },
  { combo: 'backspace', keys: 'Backspace', icon: PX.backspace },
  { combo: 'delete', keys: 'Delete', icon: PX.del },
  { combo: 'tab', keys: 'Tab', icon: PX.tab },
  { combo: 'alt+tab', keys: 'Alt + Tab', icon: PX.alttab },
  { combo: 'win', keys: 'Win', icon: PX.apps },
  { combo: 'win+d', keys: 'Win + D', icon: PX.display },
  { combo: 'alt+f4', keys: 'Alt + F4', icon: PX.closeWindow },
  { combo: 'alt+enter', keys: 'Alt + Enter', icon: PX.fullscreen },
  { combo: 'ctrl+z', keys: 'Ctrl + Z', icon: PX.undo },
  { combo: 'ctrl+y', keys: 'Ctrl + Y', icon: PX.redo },
  { combo: 'ctrl+c', keys: 'Ctrl + C', icon: PX.copy },
  { combo: 'ctrl+v', keys: 'Ctrl + V', icon: PX.paste },
];
const SPACE = { combo: 'space', keys: '', icon: PX.space };
const FKEYS = Array.from({ length: 12 }, (_, i) => `F${i + 1}`);

/**
 * Typing: changes in the text field are sent continuously as a diff against the previous content
 * (deleted characters = Backspace, new ones = text). Works with autocorrect and diacritics too.
 */
export function Keyboard(props: { send: Send; onBack: () => void; offline: boolean }) {
  const { send } = props;
  const t = useT();
  const [tab, setTab] = useState<'type' | 'keys'>('type');
  const [text, setText] = useState('');
  const prev = useRef('');
  const composing = useRef(false);
  const [pressed, setPressed] = useState<string | null>(null);
  const pressTimer = useRef<number | undefined>(undefined);

  // Shortcut: send it and briefly flash the tile, so it's visible the press was sent.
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
    // A new line on the PC = an empty field on the phone, so the text doesn't grow forever.
    prev.current = '';
    setText('');
  };

  return (
    <div className="phone sub-screen" style={{ gap: 14 }}>
      <BackHeader title={t.keyboard} back="control" backLabel={t.backToControl} onBack={props.onBack} offline={props.offline} />

      <div className="kb-tabs">
        <Segmented
          label={t.keyboardMode}
          options={[
            { id: 'type', label: t.typing },
            { id: 'keys', label: t.shortcuts },
          ]}
          value={tab}
          onChange={setTab}
        />
      </div>

      {tab === 'type' ? (
        <div style={{ flex: 1, display: 'flex', flexDirection: 'column', gap: 10, minHeight: 0 }}>
          <label htmlFor="pc-text" className="sr-only">
            {t.textForPc}
          </label>
          <textarea
            id="pc-text"
            className="kb-text"
            placeholder={t.typePlaceholder}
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
              {t.backspace}
            </button>
            <button type="button" className="big-btn primary" onClick={enter}>
              Enter
            </button>
          </div>
        </div>
      ) : (
        <div className="kb-keys">
          <span className="kb-label">{t.functionKeys}</span>
          <div className="fkeys" role="group" aria-label={t.functionKeys}>
            {FKEYS.map((k) => {
              const combo = k.toLowerCase();
              return (
                <button key={k} type="button" className={`fkey${pressed === combo ? ' pressed' : ''}`} onClick={() => press(combo)}>
                  {k}
                </button>
              );
            })}
          </div>

          <span className="kb-label">{t.shortcuts}</span>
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
                  <span className="shortcut-keys">{k === SPACE ? t.spaceKey : k.keys}</span>
                  <span className="shortcut-label">{t.shortcutLabels[k.combo]}</span>
                </span>
              </button>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
