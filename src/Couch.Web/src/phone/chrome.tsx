import { Icon } from '../shared/ui';
import { hrefOf, type Route } from './router';

export function PhoneHeader(props: { host: string; offline: boolean }) {
  return (
    <div className="brand" style={{ gap: 10, padding: '0 4px 6px' }}>
      <span className="brand-dot" style={{ width: 12, height: 12 }} />
      <span className="logo" style={{ fontSize: 24, flex: 1 }}>
        couch
      </span>
      <span style={{ fontSize: 12, color: props.offline ? 'var(--error)' : 'var(--muted)' }}>{props.offline ? 'Nepřipojeno' : props.host}</span>
    </div>
  );
}

export function TabBar(props: { current: 'modes' | 'control'; navigate: (r: Route) => void }) {
  const tab = (id: 'modes' | 'control', label: string, icon: React.ReactNode) => (
    <a
      href={hrefOf(id)}
      aria-current={props.current === id ? 'page' : undefined}
      className="tab"
      onClick={(e) => {
        e.preventDefault();
        props.navigate(id);
      }}
    >
      {icon}
      {label}
    </a>
  );
  return (
    <nav aria-label="Hlavní navigace" className="tabbar">
      {tab('modes', 'Módy', <Icon.Couch />)}
      {tab('control', 'Ovládání', <Icon.Remote />)}
    </nav>
  );
}

export function BackHeader(props: { title: string; onBack: () => void; offline: boolean }) {
  return (
    <div className="back-header">
      <a
        href={hrefOf('control')}
        className="icon-btn"
        aria-label="Zpět na ovládání"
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
