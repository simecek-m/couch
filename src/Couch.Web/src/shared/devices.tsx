import type { ReactNode } from 'react';
import { useT, type Dict } from './i18n';
import type { CommonState, DeviceBattery } from './types';
import { DeviceIcon, Icon, type DeviceStatus } from './ui';

/** Low battery: 20 % or less and not charging. */
export const isLow = (b: DeviceBattery) => b.percent !== null && b.percent <= 20 && !b.charging;

/** Battery percentage with an icon; a lightning bolt while charging, red below 20 %. */
export function Battery({ battery }: { battery: DeviceBattery }) {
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
  battery?: DeviceBattery;
}

/** Controller and headset with status and battery – the same on the PC and the phone. */
export function deviceRows(state: Pick<CommonState, 'controller' | 'batteries'>, t: Dict): DeviceRow[] {
  const rows: DeviceRow[] = [];
  const connected = state.controller.connection !== 'none';
  const pad = connected ? state.batteries.find((b) => b.kind === 'controller') : undefined;
  // Battery read but without a value = the controller reports a charging error or can't be read.
  const padProblem = connected && pad !== undefined && (pad.percent === null || isLow(pad));
  rows.push({
    key: 'controller',
    icon: <Icon.Gamepad />,
    name: state.controller.name ?? 'DualSense',
    detail: padProblem && pad?.percent === null ? t.batteryUnreadable : t.controllerConnection[state.controller.connection],
    status: !connected ? 'off' : padProblem ? 'problem' : 'on',
    battery: pad,
  });
  const headset = state.batteries.find((b) => b.kind === 'headset');
  if (headset) {
    rows.push({
      key: 'headset',
      icon: <Icon.Headphones />,
      name: headset.name,
      detail: headset.percent === null ? t.headsetOff : headset.charging ? t.charging : isLow(headset) ? t.lowBattery : t.connected,
      status: headset.percent === null ? 'off' : isLow(headset) ? 'problem' : 'on',
      battery: headset,
    });
  }
  return rows;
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
