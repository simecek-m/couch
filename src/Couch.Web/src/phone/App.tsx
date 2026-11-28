import { useEffect } from 'react';
import { clearPhoneToken, getToken, useLiveState } from '../shared/api';
import type { PhoneState } from '../shared/types';
import { useLanguage, useT } from '../shared/i18n';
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
  // /m/pair without a key on a paired phone (app added to the home screen from the Paired screen): go straight to the modes.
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
  useLanguage(live.state?.language);
  const t = useT();

  // Token rejected by the server (phone removed on the PC): forget it.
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
        <span className="muted">{live.connection === 'closed' ? t.pcUnreachable : t.connecting}</span>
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
  const t = useT();
  return (
    <div className="phone center-screen" style={{ textAlign: 'center' }}>
      <span className="brand">
        <Logo size={24} />
      </span>
      <h1 style={{ margin: 0, fontSize: 26, fontWeight: 700, letterSpacing: '-0.02em' }}>
        {props.removed ? t.noLongerPaired : t.notPaired}
      </h1>
      <span className="muted" style={{ lineHeight: 1.5, maxWidth: 300 }}>
        {isStandalone() ? t.notPairedStandalone : t.notPairedBrowser}
      </span>
      <button type="button" className="big-btn primary" style={{ marginTop: 8, padding: '0 32px' }} onClick={props.onPair}>
        {t.enterCodeFromPc}
      </button>
    </div>
  );
}
