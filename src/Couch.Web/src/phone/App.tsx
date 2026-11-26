import { useEffect } from 'react';
import { clearPhoneToken, getToken, useLiveState } from '../shared/api';
import type { PhoneState } from '../shared/types';
import { Control } from './Control';
import { Keyboard } from './Keyboard';
import { Modes } from './Modes';
import { Mouse } from './Mouse';
import { Pair } from './Pair';
import { useRoute, type Route } from './router';

export function App() {
  const [route, navigate] = useRoute();
  if (route === 'pair') return <Pair />;
  if (!getToken()) return <NotPaired />;
  return <Paired route={route} navigate={navigate} />;
}

function Paired(props: { route: Route; navigate: (r: Route) => void }) {
  const { route, navigate } = props;
  const live = useLiveState<PhoneState>();

  // Token odmítnutý serverem (telefon odebraný na PC): zapomenout ho.
  useEffect(() => {
    if (live.connection === 'unauthorized') clearPhoneToken();
  }, [live.connection]);

  if (live.connection === 'unauthorized') return <NotPaired removed />;
  if (!live.state) {
    return (
      <div className="phone center-screen">
        <span className="logo" style={{ fontSize: 32, color: 'var(--accent)' }}>
          couch
        </span>
        <span className="muted">{live.connection === 'closed' ? 'PC je nedostupné. Běží Couch a je telefon na stejné Wi-Fi?' : 'Připojuji…'}</span>
      </div>
    );
  }

  const offline = live.connection !== 'open';
  switch (route) {
    case 'mouse':
      return <Mouse send={live.send} onBack={() => navigate('control')} offline={offline} />;
    case 'keyboard':
      return <Keyboard send={live.send} onBack={() => navigate('control')} offline={offline} />;
    case 'control':
      return <Control state={live.state} navigate={navigate} offline={offline} />;
    default:
      return <Modes state={live.state} navigate={navigate} offline={offline} />;
  }
}

function NotPaired(props: { removed?: boolean }) {
  return (
    <div className="phone center-screen" style={{ textAlign: 'center' }}>
      <span className="logo" style={{ fontSize: 32, color: 'var(--accent)' }}>
        couch
      </span>
      <h1 className="display" style={{ margin: 0, fontSize: 28, letterSpacing: '-0.03em' }}>
        {props.removed ? 'Telefon už není spárovaný' : 'Telefon není spárovaný'}
      </h1>
      <span className="muted" style={{ lineHeight: 1.5, maxWidth: 300 }}>
        Na PC otevři Couch → Nastavení → Ovládání z telefonu → Spárovat telefon a naskenuj QR kód fotoaparátem.
      </span>
    </div>
  );
}
