import { useT } from '../shared/i18n';
import { BrandMark, Icon } from '../shared/ui';
import { hrefOf, type Route } from './router';

/** Main page header: the logo with the PC name below it, the control button on the right. */
export function PhoneHeader(props: { host: string; offline: boolean; navigate: (r: Route) => void }) {
  const t = useT();
  return (
    <div className="phone-header">
      <BrandMark size={26} />
      <div className="phone-header-title">
        <span className="pixel brand-name" style={{ fontSize: 18, textShadow: '1px 0 0 var(--text), 3px 3px 0 var(--accent-shadow)' }}>
          couch
        </span>
        <span className="phone-header-host" style={{ color: props.offline ? 'var(--error)' : 'var(--muted)' }}>
          {props.offline ? t.notConnected : props.host}
        </span>
      </div>
      <a
        href={hrefOf('control')}
        className="icon-btn"
        aria-label={t.control}
        onClick={(e) => {
          e.preventDefault();
          props.navigate('control');
        }}
      >
        <Icon.Gamepad />
      </a>
    </div>
  );
}

export function BackHeader(props: { title: string; back: Route; backLabel: string; onBack: () => void; offline: boolean }) {
  const t = useT();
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
      <span className="back-header-title">{props.title}</span>
      {props.offline && <span style={{ fontSize: 12, color: 'var(--error)' }}>{t.notConnected}</span>}
    </div>
  );
}
