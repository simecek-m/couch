import { useEffect } from 'react';
import { clearPhoneToken, getToken, useLiveState } from '../shared/api';
import type { PhoneState } from '../shared/types';
import { useAppearance } from '../shared/theme';
import { Logo } from '../shared/ui';
import { Control } from './Control';
import { Keyboard } from './Keyboard';
import { Modes } from './Modes';
import { Mouse } from './Mouse';
import { isStandalone, Pair, urlPairKey } from './Pair';
import { useRoute, type Route } from './router';

export function App() {
  const [route, navigate] = useRoute();
  const paired = getToken() !== null;
  // /m/pair bez klíče u spárovaného telefonu (aplikace přidaná na plochu z obrazovky Spárováno): rovnou na módy.
  const strayPair = route === 'pair' && paired && !urlPairKey();
  useEffect(() => {
    if (strayPair) history.replaceState(null, '', '/m/');
  }, [strayPair]);

  if (route === 'pair' && !strayPair) return <Pair />;
  if (!paired) return <NotPaired onPair={() => navigate('pair')} />;
  return <Paired route={strayPair ? 'modes' : route} navigate={navigate} />;
}

function Paired(props: { route: Route; navigate: (r: Route) => void }) {
  const { route, navigate } = props;
  const live = useLiveState<PhoneState>();
  useAppearance(live.state?.appearance);

  // Token odmítnutý serverem (telefon odebraný na PC): zapomenout ho.
  useEffect(() => {
    if (live.connection === 'unauthorized') clearPhoneToken();
  }, [live.connection]);

  if (live.connection === 'unauthorized') return <NotPaired removed onPair={() => navigate('pair')} />;
  if (!live.state) {
    return (
      <div className="phone center-screen">
        <span className="brand">
          <Logo size={24} />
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

function NotPaired(props: { removed?: boolean; onPair: () => void }) {
  return (
    <div className="phone center-screen" style={{ textAlign: 'center' }}>
      <span className="brand">
        <Logo size={24} />
      </span>
      <h1 style={{ margin: 0, fontSize: 26, fontWeight: 700, letterSpacing: '-0.02em' }}>
        {props.removed ? 'Telefon už není spárovaný' : 'Telefon není spárovaný'}
      </h1>
      <span className="muted" style={{ lineHeight: 1.5, maxWidth: 300 }}>
        {isStandalone()
          ? 'Na PC otevři Couch → Nastavení → Ovládání z telefonu → Spárovat telefon a zadej sem kód, který se ukáže.'
          : 'Na PC otevři Couch → Nastavení → Ovládání z telefonu → Spárovat telefon a naskenuj QR kód fotoaparátem, nebo zadej kód.'}
      </span>
      <button type="button" className="big-btn primary" style={{ marginTop: 8, padding: '0 32px' }} onClick={props.onPair}>
        Zadat kód z PC
      </button>
    </div>
  );
}
