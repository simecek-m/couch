import { Icon } from '../shared/ui';
import { hrefOf, type Route } from './router';

/** Hlavička hlavní stránky: logo a název PC uprostřed, vpravo schované tlačítko na ovládání. */
export function PhoneHeader(props: { host: string; offline: boolean; navigate: (r: Route) => void }) {
  return (
    <div className="phone-header">
      <span aria-hidden="true" />
      <div className="phone-header-title">
        <span className="logo" style={{ fontSize: 24, lineHeight: 1.1 }}>
          couch
        </span>
        <span className="phone-header-host" style={{ color: props.offline ? 'var(--error)' : 'var(--muted)' }}>
          {props.offline ? 'Nepřipojeno' : props.host}
        </span>
      </div>
      <a
        href={hrefOf('control')}
        className="icon-btn"
        aria-label="Ovládání"
        onClick={(e) => {
          e.preventDefault();
          props.navigate('control');
        }}
      >
        <Icon.Sliders />
      </a>
    </div>
  );
}

export function BackHeader(props: { title: string; back: Route; backLabel: string; onBack: () => void; offline: boolean }) {
  return (
    <div className="back-header">
      <a
        href={hrefOf(props.back)}
        className="icon-btn"
        aria-label={props.backLabel}
        onClick={(e) => {
          e.preventDefault();
          props.onBack();
        }}
      >
        <Icon.ChevronLeft />
      </a>
      <span className="display" style={{ fontSize: 24, letterSpacing: '-0.03em', flex: 1 }}>
        {props.title}
      </span>
      {props.offline && <span style={{ fontSize: 12, color: 'var(--error)' }}>Nepřipojeno</span>}
    </div>
  );
}
