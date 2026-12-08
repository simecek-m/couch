import type { CSSProperties, ReactNode } from 'react';
import '@fontsource/ibm-plex-sans/400.css';
import '@fontsource/ibm-plex-sans/500.css';
import '@fontsource/ibm-plex-sans/600.css';
import '@fontsource/ibm-plex-sans/700.css';
import '@fontsource/jetbrains-mono/500.css';
import '@fontsource/jetbrains-mono/700.css';
import '@fontsource/press-start-2p/400.css';
import './styles.css';
import { useT } from './i18n';

export interface Option<T extends string> {
  id: T;
  label: string;
}

/** Switch options from identifiers and their labels. */
export const options = <T extends string>(ids: readonly T[], labels: Record<T, string>): Option<T>[] => ids.map((id) => ({ id, label: labels[id] }));

/** Segmented switch from the design (Display, Audio, Steam). */
export function Segmented<T extends string>(props: {
  label: string;
  options: Option<T>[];
  value: T;
  onChange: (v: T) => void;
  variant?: 'pill' | 'grid';
  disabled?: boolean;
}) {
  const { label, options, value, onChange, variant = 'pill', disabled } = props;
  return (
    <div
      role="group"
      aria-label={label}
      className={variant === 'grid' ? 'seg-grid' : 'seg'}
      style={variant === 'grid' ? { gridTemplateColumns: `repeat(${options.length}, minmax(0, 1fr))` } : undefined}
    >
      {options.map((o) => (
        <button key={o.id} type="button" aria-pressed={value === o.id} disabled={disabled} onClick={() => onChange(o.id)}>
          {o.label}
        </button>
      ))}
    </div>
  );
}

/** Row with a checkbox (role checkbox); the whole row is clickable. */
export function CheckRow(props: { label: string; description?: ReactNode; icon?: ReactNode; checked: boolean; onChange: (v: boolean) => void; last?: boolean }) {
  const { label, description, icon, checked, onChange, last } = props;
  return (
    <button
      type="button"
      role="checkbox"
      aria-checked={checked}
      onClick={() => onChange(!checked)}
      className="settings-row check-row"
      style={last ? { borderBottom: 'none' } : undefined}
    >
      {icon}
      <span className="row-text">
        <span className="row-label">{label}</span>
        {description && <span className="row-desc">{description}</span>}
      </span>
      <span className="check-box">
        <Px d={PX.check} />
      </span>
    </button>
  );
}

/** Loading: three pixels blink in turn. */
export function Spinner(props: { label?: string; style?: CSSProperties }) {
  return (
    <span className="spinner" style={props.style} role={props.label ? 'img' : undefined} aria-label={props.label} aria-hidden={props.label ? undefined : true}>
      <i />
    </span>
  );
}

/** Logo mark: pixel controller in the text color with a cable in the logo color (a 10 × 11 crop of the 16 × 16 icon grid). */
const MARK_BODY = 'M3 8h10v5h-10z M5 9h1v1h-1z M4 10h3v1h-3z M5 11h1v1h-1z';
const MARK_ACCENT = 'M7 5h1v3h-1z M8 4h3v1h-3z M11 2h1v2h-1z M10 10h1v1h-1z M11 9h1v1h-1z';

/** The mark is drawn in whole pixels, `size` is the approximate height; it's rounded to a multiple of 11. */
export function BrandMark(props: { size?: number }) {
  const scale = Math.max(1, Math.round((props.size ?? 22) / 11));
  return (
    <svg className="brand-mark" width={10 * scale} height={11 * scale} viewBox="3 2 10 11" shapeRendering="crispEdges" aria-hidden="true">
      <path d={MARK_BODY} fill="var(--text)" fillRule="evenodd" />
      <path d={MARK_ACCENT} fill="var(--logo-accent)" />
    </svg>
  );
}

/** Logo: pixel controller and the word "couch" in the pixel font. */
export function Logo(props: { size?: number; markSize?: number; shadow?: number }) {
  const size = props.size ?? 18;
  const shadow = props.shadow ?? 3;
  return (
    <>
      <BrandMark size={props.markSize ?? Math.round(size * 1.35)} />
      <span className="pixel brand-name" style={{ fontSize: size, textShadow: `${shadow}px ${shadow}px 0 var(--accent-shadow)` }}>
        couch
      </span>
    </>
  );
}

export type DeviceStatus = 'on' | 'off' | 'problem';

/** Device icon colored by status: gray disconnected, green connected, red problem. */
export function DeviceIcon({ icon, status }: { icon: ReactNode; status: DeviceStatus }) {
  const label = useT().deviceStatus[status];
  return (
    <span className={`device-icon ${status}`} role="img" aria-label={label} title={label}>
      {icon}
    </span>
  );
}

/** 16×16 pixel icon drawn with rectangles; the size scales in whole multiples. */
function Px(props: { d: string; size?: number; color?: string; children?: ReactNode }) {
  const s = props.size ?? 16;
  return (
    <svg className="px-icon" width={s} height={s} viewBox="0 0 16 16" aria-hidden="true">
      <path d={props.d} fill={props.color ?? 'currentColor'} fillRule="evenodd" />
      {props.children}
    </svg>
  );
}

export const PX = {
  gear: 'M6 1h4v2h-4z M6 13h4v2h-4z M1 6h2v4h-2z M13 6h2v4h-2z M3 3h10v10h-10z M6 6h4v4h-4z',
  close: 'M3 3h2v2h-2z M5 5h2v2h-2z M7 7h2v2h-2z M9 9h2v2h-2z M11 11h2v2h-2z M11 3h2v2h-2z M9 5h2v2h-2z M5 9h2v2h-2z M3 11h2v2h-2z',
  pad: 'M3 5h10v1h1v1h1v5h-1v1h-3v-1h-1v-1h-4v1h-1v1h-3v-1h-1v-5h1v-1h1z M5 7h1v1h1v1h-1v1h-1v-1h-1v-1h1z M10 7h1v1h-1z M11 9h1v1h-1z',
  headset: 'M3 5h1v3h-1z M4 4h1v1h-1z M5 3h6v1h-6z M11 4h1v1h-1z M12 5h1v3h-1z M2 8h3v5h-3z M11 8h3v5h-3z',
  phone: 'M5 1h6v14h-6z M6 2h4v10h-4z M7 13h2v1h-2z',
  display: 'M1 2h14v10h-14z M2 3h12v8h-12z M7 12h2v2h-2z M4 14h8v1h-8z',
  apps: 'M2 2h5v5h-5z M9 2h5v5h-5z M2 9h5v5h-5z M9 9h5v5h-5z',
  check: 'M1 7h2v2h-2z M3 9h2v2h-2z M5 11h2v2h-2z M7 9h2v2h-2z M9 7h2v2h-2z M11 5h2v2h-2z M13 3h2v2h-2z',
  plus: 'M7 3h2v10h-2z M3 7h4v2h-4z M9 7h4v2h-4z',
  chevronLeft: 'M9 3h2v2h-2z M7 5h2v2h-2z M5 7h2v2h-2z M7 9h2v2h-2z M9 11h2v2h-2z',
  chevronDown: 'M3 5h2v2h-2z M5 7h2v2h-2z M7 9h2v2h-2z M9 7h2v2h-2z M11 5h2v2h-2z',
  chevronRight: 'M5 3h2v2h-2z M7 5h2v2h-2z M9 7h2v2h-2z M7 9h2v2h-2z M5 11h2v2h-2z',
  folder: 'M1 3h6v1h1v1h7v9h-14z M2 6h12v7h-12z',
  reload: 'M4 2h7v2h-7z M11 0h1v1h1v1h1v1h1v1h-1v1h-1v1h-1v1h-1z M2 4h2v8h-2z M4 12h8v2h-8z M12 8h2v4h-2z',
  mouse: 'M5 2h6v12h-6z M6 3h4v10h-4z M7 4h2v3h-2z',
  keyboard: 'M1 4h14v8h-14z M2 5h12v6h-12z M3 6h2v1h-2z M6 6h2v1h-2z M9 6h2v1h-2z M12 6h1v1h-1z M4 9h8v1h-8z',
  // Keyboard shortcuts
  enter: 'M12 3h2v8h-12v-2h10z M4 7h2v2h-2z M4 11h2v2h-2z',
  tab: 'M2 7h9v2h-9z M9 5h2v2h-2z M9 9h2v2h-2z M13 3h2v10h-2z',
  alttab: 'M1 1h9v2h-9z M1 3h2v7h-2z M5 5h10v10h-10z',
  closeWindow: 'M1 2h14v12h-14z M2 3h12v10h-12z M5 6h2v2h-2z M9 6h2v2h-2z M7 8h2v2h-2z M5 10h2v2h-2z M9 10h2v2h-2z',
  undo: 'M3 6h9v2h-9z M12 8h2v4h-2z M6 12h6v2h-6z M5 4h2v2h-2z M5 8h2v2h-2z',
  redo: 'M4 6h9v2h-9z M2 8h2v4h-2z M4 12h6v2h-6z M9 4h2v2h-2z M9 8h2v2h-2z',
  fullscreen: 'M1 1h5v2h-3v3h-2z M10 1h5v5h-2v-3h-3z M1 10h2v3h3v2h-5z M13 10h2v5h-5v-2h3z',
  copy: 'M2 1h8v2h-8z M2 3h2v8h-2z M6 5h8v10h-8z M8 7h4v6h-4z',
  paste: 'M3 3h10v12h-10z M5 5h6v8h-6z M6 1h4v2h-4z',
  space: 'M2 9h2v3h-2z M2 12h12v2h-12z M12 9h2v3h-2z',
  backspace: 'M5 3h10v10h-10z M3 5h2v6h-2z M1 7h2v2h-2z M8 5h2v2h-2z M12 5h2v2h-2z M10 7h2v2h-2z M8 9h2v2h-2z M12 9h2v2h-2z',
  del: 'M1 3h10v10h-10z M11 5h2v6h-2z M13 7h2v2h-2z M3 5h2v2h-2z M7 5h2v2h-2z M5 7h2v2h-2z M3 9h2v2h-2z M7 9h2v2h-2z',
};

export const Icon = {
  Gear: () => <Px d={PX.gear} />,
  Close: () => <Px d={PX.close} />,
  Screen: () => <Px d={PX.display} />,
  Headphones: () => <Px d={PX.headset} />,
  Gamepad: () => <Px d={PX.pad} />,
  Phone: () => <Px d={PX.phone} />,
  Apps: () => <Px d={PX.apps} />,
  Check: (p: { size?: number }) => <Px d={PX.check} size={p.size ?? 32} />,
  Plus: () => <Px d={PX.plus} />,
  Mouse: () => <Px d={PX.mouse} />,
  Folder: () => <Px d={PX.folder} />,
  Reload: () => <Px d={PX.reload} />,
  Keyboard: () => <Px d={PX.keyboard} />,
  ChevronLeft: () => <Px d={PX.chevronLeft} />,
  ChevronRight: () => <Px d={PX.chevronRight} />,
  ChevronDown: () => <Px d={PX.chevronDown} />,
  Key: (p: { d: string }) => <Px d={p.d} />,
  /** A hand with sparks on the touchpad surface. */
  Hand: () => (
    <Px d="M6 2h2v6h-2z M8 5h2v3h-2z M10 6h2v2h-2z M4 8h9v4h-9z M3 7h2v3h-2z M5 12h7v3h-7z" size={48} color="var(--ghost)">
      <path d="M4 1h1v1h-1z M9 1h1v1h-1z M3 3h1v1h-1z M10 3h1v1h-1z" fill="var(--accent)" />
    </Px>
  ),
};
