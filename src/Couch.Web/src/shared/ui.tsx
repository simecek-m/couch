import type { ReactNode } from 'react';
import '@fontsource/inter/400.css';
import '@fontsource/inter/500.css';
import '@fontsource/inter/600.css';
import '@fontsource/space-grotesk/500.css';
import '@fontsource/space-grotesk/600.css';
import '@fontsource/space-grotesk/700.css';
import '@fontsource/unbounded/800.css';
import './styles.css';

export interface Option<T extends string> {
  id: T;
  label: string;
}

/** Pilulkový přepínač z návrhu (Obraz, Zvuk, Steam). */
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

/** Řádek s přepínačem (role switch), celý řádek je klikací. */
export function SwitchRow(props: { label: string; description?: ReactNode; checked: boolean; onChange: (v: boolean) => void; last?: boolean }) {
  const { label, description, checked, onChange, last } = props;
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      onClick={() => onChange(!checked)}
      className="settings-row switch-row"
      style={last ? { borderBottom: 'none' } : undefined}
    >
      <span className="row-text">
        <span className="row-label">{label}</span>
        {description && <span className="row-desc">{description}</span>}
      </span>
      <span className="switch-track">
        <span className="switch-knob" />
      </span>
    </button>
  );
}

export type DeviceStatus = 'on' | 'off' | 'problem';

const STATUS_LABEL: Record<DeviceStatus, string> = { on: 'připojeno', off: 'odpojeno', problem: 'problém' };

/** Ikona zařízení obarvená podle stavu: šedá odpojeno, zelená připojeno, červená problém. */
export function DeviceIcon({ icon, status }: { icon: ReactNode; status: DeviceStatus }) {
  return (
    <span className={`device-icon ${status}`} role="img" aria-label={STATUS_LABEL[status]} title={STATUS_LABEL[status]}>
      {icon}
    </span>
  );
}

const svg = {
  width: 22,
  height: 22,
  viewBox: '0 0 24 24',
  fill: 'none',
  stroke: 'currentColor',
  strokeWidth: 1.8,
  strokeLinecap: 'round' as const,
  strokeLinejoin: 'round' as const,
  'aria-hidden': true,
};

export const Icon = {
  Gear: (p: { size?: number }) => (
    <svg {...svg} width={p.size ?? 20} height={p.size ?? 20}>
      <path d="M10.3 4.3a1.7 1.7 0 0 1 3.4 0 1.7 1.7 0 0 0 2.6 1.1 1.7 1.7 0 0 1 2.4 2.4 1.7 1.7 0 0 0 1 2.5 1.7 1.7 0 0 1 0 3.4 1.7 1.7 0 0 0-1 2.6 1.7 1.7 0 0 1-2.4 2.4 1.7 1.7 0 0 0-2.6 1 1.7 1.7 0 0 1-3.4 0 1.7 1.7 0 0 0-2.5-1 1.7 1.7 0 0 1-2.4-2.4 1.7 1.7 0 0 0-1.1-2.6 1.7 1.7 0 0 1 0-3.4 1.7 1.7 0 0 0 1.1-2.5 1.7 1.7 0 0 1 2.4-2.4 1.7 1.7 0 0 0 2.5-1.1z" />
      <circle cx="12" cy="12" r="3" />
    </svg>
  ),
  Close: () => (
    <svg {...svg} width={18} height={18} strokeWidth={2}>
      <path d="M6 6l12 12M18 6 6 18" />
    </svg>
  ),
  Screen: () => (
    <svg {...svg}>
      <rect x="3" y="4" width="18" height="12" rx="2" />
      <path d="M8 20h8M12 16v4" />
    </svg>
  ),
  Headphones: () => (
    <svg {...svg}>
      <path d="M3 14v-2a9 9 0 0 1 18 0v2" />
      <rect x="3" y="14" width="4" height="6" rx="1.5" />
      <rect x="17" y="14" width="4" height="6" rx="1.5" />
    </svg>
  ),
  Gamepad: () => (
    <svg {...svg}>
      <path d="M7.5 7h9a5 5 0 0 1 4.9 4l.9 4.6a2.6 2.6 0 0 1-4.6 2.1L16 16H8l-1.7 1.7a2.6 2.6 0 0 1-4.6-2.1l.9-4.6A5 5 0 0 1 7.5 7z" />
      <path d="M7 10.5v3M5.5 12h3" />
      <path d="M15.5 11h.01M17.5 13h.01" />
    </svg>
  ),
  Phone: () => (
    <svg {...svg}>
      <rect x="6" y="2.5" width="12" height="19" rx="2.5" />
      <path d="M11 18.5h2" />
    </svg>
  ),
  Apps: () => (
    <svg {...svg}>
      <rect x="3" y="3" width="7" height="7" rx="1.5" />
      <rect x="14" y="3" width="7" height="7" rx="1.5" />
      <rect x="3" y="14" width="7" height="7" rx="1.5" />
      <rect x="14" y="14" width="7" height="7" rx="1.5" />
    </svg>
  ),
  Check: (p: { size?: number }) => (
    <svg {...svg} width={p.size ?? 28} height={p.size ?? 28} strokeWidth={2.4}>
      <path d="M5 12l5 5L20 7" />
    </svg>
  ),
  Plus: () => (
    <svg {...svg} width={16} height={16} strokeWidth={2}>
      <path d="M12 5v14M5 12h14" />
    </svg>
  ),
  Couch: () => (
    <svg {...svg}>
      <path d="M4 11V8a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v3" />
      <path d="M2 13a2 2 0 0 1 4 0v2h12v-2a2 2 0 0 1 4 0v4a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1z" />
    </svg>
  ),
  Remote: () => (
    <svg {...svg}>
      <rect x="4" y="3" width="16" height="18" rx="3" />
      <path d="M4 13h16M12 13v8" />
    </svg>
  ),
  Sliders: () => (
    <svg {...svg} width={20} height={20}>
      <path d="M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12" />
      <circle cx="16" cy="6" r="2" />
      <circle cx="10" cy="12" r="2" />
      <circle cx="18" cy="18" r="2" />
    </svg>
  ),
  Mouse: () => (
    <svg {...svg}>
      <rect x="6" y="3" width="12" height="18" rx="6" />
      <path d="M12 7v4" />
    </svg>
  ),
  Keyboard: () => (
    <svg {...svg}>
      <rect x="2" y="6" width="20" height="12" rx="2" />
      <path d="M6 10h.01M10 10h.01M14 10h.01M18 10h.01M7 14h10" />
    </svg>
  ),
  ChevronRight: () => (
    <svg {...svg} width={20} height={20} strokeWidth={2}>
      <path d="M9 6l6 6-6 6" />
    </svg>
  ),
  ChevronLeft: () => (
    <svg {...svg} width={20} height={20} strokeWidth={2}>
      <path d="M15 6l-6 6 6 6" />
    </svg>
  ),
  Speaker: (p: { muted: boolean }) => (
    <svg {...svg} width={20} height={20}>
      <path d="M11 5 6 9H2v6h4l5 4z" />
      <path d={p.muted ? 'M22 9l-6 6M16 9l6 6' : 'M15.5 8.5a5 5 0 0 1 0 7M18.5 5.5a9 9 0 0 1 0 13'} />
    </svg>
  ),
  Backspace: () => (
    <svg {...svg} width={20} height={20}>
      <path d="M21 5H9l-6 7 6 7h12a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1z" />
      <path d="M17 9l-5 6M12 9l5 6" />
    </svg>
  ),
};
