import { useEffect, useState } from 'react';

export type Route = 'modes' | 'control' | 'mouse' | 'keyboard' | 'pair';

const PATHS: Record<Route, string> = {
  modes: '/m/',
  control: '/m/control',
  mouse: '/m/mouse',
  keyboard: '/m/keyboard',
  pair: '/m/pair',
};

function parse(pathname: string): Route {
  const p = pathname.replace(/\/+$/, '');
  const found = (Object.keys(PATHS) as Route[]).find((r) => PATHS[r].replace(/\/+$/, '') === p);
  return found ?? 'modes';
}

/** Simple routing via the History API (the /m/* page always returns the same index.html). */
export function useRoute(): [Route, (r: Route) => void] {
  const [route, setRoute] = useState<Route>(() => parse(location.pathname));
  useEffect(() => {
    const onPop = () => setRoute(parse(location.pathname));
    window.addEventListener('popstate', onPop);
    return () => window.removeEventListener('popstate', onPop);
  }, []);
  const navigate = (r: Route) => {
    if (r === route) return;
    history.pushState(null, '', PATHS[r]);
    setRoute(r);
    window.scrollTo(0, 0);
  };
  return [route, navigate];
}

export function hrefOf(r: Route) {
  return PATHS[r];
}
