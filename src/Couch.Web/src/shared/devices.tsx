import type { ReactNode } from 'react';
import { useT, type Dict } from './i18n';
import type { BatteryState, CommonState, DeviceInfo, DeviceKind } from './types';
import { DeviceIcon, Icon, type DeviceStatus } from './ui';

/** Low battery: 20 % or less and not charging. */
export const isLow = (b: BatteryState) => b.percent !== null && b.percent <= 20 && !b.charging;

/** Battery percentage with an icon; a lightning bolt while charging, red below 20 %. */
export function Battery({ battery }: { battery: BatteryState }) {
  const t = useT();
  if (battery.percent === null) return null;
  const p = Math.max(0, Math.min(100, battery.percent));
  const low = isLow(battery);
  const label = t.battery(p, battery.charging);
  return (
    <span className={`battery${low ? ' low' : ''}${battery.charging ? ' charging' : ''}`} title={label} aria-label={label} role="img">
      <svg width="22" height="12" viewBox="0 0 22 12" aria-hidden="true">
        <rect x="0.75" y="0.75" width="18" height="10.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
        <rect x="20" y="3.5" width="1.75" height="5" fill="currentColor" />
        <rect className="battery-fill" x="2.5" y="2.5" width={Math.max(1.5, (14.5 * p) / 100)} height="7" />
        {battery.charging && <path d="M10.5 1.8 7.2 6.4h2.6l-1.2 3.8 3.5-4.9H9.5z" className="battery-bolt" />}
      </svg>
      <span>{t.percent(p)}</span>
    </span>
  );
}

export interface DeviceRow {
  key: string;
  icon: ReactNode;
  name: string;
  detail: string;
  status: DeviceStatus;
  battery?: BatteryState;
}

export const KIND_ICONS: Record<DeviceKind, () => ReactNode> = {
  controller: () => <Icon.Gamepad />,
  headset: () => <Icon.Headphones />,
  mouse: () => <Icon.Mouse />,
  keyboard: () => <Icon.Keyboard />,
  other: () => <Icon.Apps />,
};

/**
 * Devices from the plugins with status and battery, the same on the PC and the phone. Controllers come first;
 * with none connected, a placeholder row says so.
 */
export function deviceRows(state: Pick<CommonState, 'devices'>, t: Dict): DeviceRow[] {
  const order = (d: DeviceInfo) => (d.kind === 'controller' ? 0 : 1);
  const devices = [...state.devices].sort((a, b) => order(a) - order(b));
  const rows = devices.map((d) => deviceRow(d, t));
  if (!devices.some((d) => d.kind === 'controller')) {
    rows.unshift({ key: 'controller', icon: KIND_ICONS.controller(), name: t.controllerPlaceholder, detail: t.controllerConnection.none, status: 'off' });
  }
  return rows;
}

function deviceRow(d: DeviceInfo, t: Dict): DeviceRow {
  const b = d.battery ?? undefined;
  const base = { key: d.id, icon: KIND_ICONS[d.kind](), name: d.name, battery: b };
  if (d.kind === 'controller') {
    // A controller is on while it's present; no battery value means it reports a charging error or can't be read.
    const problem = b !== undefined && (b.percent === null || isLow(b));
    return { ...base, detail: b?.percent === null ? t.batteryUnreadable : t.controllerConnection[d.connection], status: problem ? 'problem' : 'on' };
  }
  // Other devices can be present (their dongle is) yet turned off: no answer to the battery query.
  if (b === undefined) return { ...base, detail: t.connected, status: 'on' };
  return {
    ...base,
    detail: b.percent === null ? (d.kind === 'headset' ? t.headsetOff : t.deviceOff) : b.charging ? t.charging : isLow(b) ? t.lowBattery : t.connected,
    status: b.percent === null ? 'off' : isLow(b) ? 'problem' : 'on',
  };
}

/** Device row: icon colored by status, name, status and battery on the right. */
export function DeviceChip({ row, className = 'chip' }: { row: DeviceRow; className?: string }) {
  return (
    <div className={className}>
      <DeviceIcon icon={row.icon} status={row.status} />
      <span className="chip-text">
        <span>{row.name}</span>
        <span>{row.detail}</span>
      </span>
      {row.battery && <Battery battery={row.battery} />}
    </div>
  );
}
