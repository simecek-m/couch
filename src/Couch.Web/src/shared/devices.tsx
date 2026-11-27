import type { ReactNode } from 'react';
import type { CommonState, DeviceBattery } from './types';
import { DeviceIcon, Icon, type DeviceStatus } from './ui';

const CONTROLLER_LABEL = { none: 'Nepřipojeno', bluetooth: 'Bluetooth', usb: 'Kabel' } as const;

/** Slabá baterie: 20 % a méně a nenabíjí se. */
export const isLow = (b: DeviceBattery) => b.percent !== null && b.percent <= 20 && !b.charging;

/** Procenta baterie s ikonou; při nabíjení blesk, pod 20 % červeně. */
export function Battery({ battery }: { battery: DeviceBattery }) {
  if (battery.percent === null) return null;
  const p = Math.max(0, Math.min(100, battery.percent));
  const low = isLow(battery);
  const label = `Baterie ${p} %${battery.charging ? ', nabíjí se' : ''}`;
  return (
    <span className={`battery${low ? ' low' : ''}${battery.charging ? ' charging' : ''}`} title={label} aria-label={label} role="img">
      <svg width="22" height="12" viewBox="0 0 22 12" aria-hidden="true">
        <rect x="0.75" y="0.75" width="18" height="10.5" rx="2.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
        <rect x="20" y="3.5" width="1.75" height="5" rx="0.8" fill="currentColor" />
        <rect className="battery-fill" x="2.5" y="2.5" width={Math.max(1, (14.5 * p) / 100)} height="7" rx="1.2" />
        {battery.charging && <path d="M10.5 1.8 7.2 6.4h2.6l-1.2 3.8 3.5-4.9H9.5z" className="battery-bolt" />}
      </svg>
      <span>{p} %</span>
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

/** Ovladač a sluchátka se stavem a baterií – stejné na PC i v telefonu. */
export function deviceRows(state: Pick<CommonState, 'controller' | 'batteries'>): DeviceRow[] {
  const rows: DeviceRow[] = [];
  const connected = state.controller.connection !== 'none';
  const pad = connected ? state.batteries.find((b) => b.kind === 'controller') : undefined;
  // Baterie přečtená, ale bez hodnoty = ovladač hlásí chybu nabíjení nebo nejde číst.
  const padProblem = connected && pad !== undefined && (pad.percent === null || isLow(pad));
  rows.push({
    key: 'controller',
    icon: <Icon.Gamepad />,
    name: state.controller.name ?? 'DualSense',
    detail: padProblem && pad?.percent === null ? 'Baterie nejde přečíst' : CONTROLLER_LABEL[state.controller.connection],
    status: !connected ? 'off' : padProblem ? 'problem' : 'on',
    battery: pad,
  });
  const headset = state.batteries.find((b) => b.kind === 'headset');
  if (headset) {
    rows.push({
      key: 'headset',
      icon: <Icon.Headphones />,
      name: headset.name,
      detail: headset.percent === null ? 'Vypnutá' : headset.charging ? 'Nabíjí se' : isLow(headset) ? 'Slabá baterie' : 'Připojeno',
      status: headset.percent === null ? 'off' : isLow(headset) ? 'problem' : 'on',
      battery: headset,
    });
  }
  return rows;
}

/** Řádek zařízení: ikona obarvená podle stavu, název, stav a baterie vpravo. */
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
