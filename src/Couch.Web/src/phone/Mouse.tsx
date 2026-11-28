import { useEffect, useRef } from 'react';
import { useT } from '../shared/i18n';
import { Icon } from '../shared/ui';
import { BackHeader } from './chrome';

type Send = (msg: unknown) => void;

const TAP_MAX_MS = 250;
const TAP_MAX_MOVE = 8;
const DOUBLE_TAP_MS = 300;
const DOUBLE_TAP_DIST = 40;

/**
 * Full-screen touchpad. The phone recognizes gestures, the server gets only move / button / click / scroll:
 * tap = click, 2-finger tap = right click, 2-finger drag = scroll, double tap and drag = drag.
 * Movement is merged per frame (requestAnimationFrame).
 */
export function Mouse(props: { send: Send; onBack: () => void; offline: boolean }) {
  const t = useT();
  const padRef = useRef<HTMLDivElement>(null);
  const sendRef = useRef(props.send);
  sendRef.current = props.send;

  useEffect(() => {
    const pad = padRef.current!;
    const send = (m: unknown) => sendRef.current(m);

    let mode: 'idle' | 'one' | 'two' | 'ignore' = 'idle';
    let startT = 0;
    let startX = 0;
    let startY = 0;
    let lastX = 0;
    let lastY = 0;
    let moved = false;
    let dragArmed = false;
    let dragging = false;
    let lastTapT = 0;
    let lastTapX = 0;
    let lastTapY = 0;
    let accX = 0;
    let accY = 0;
    let accScroll = 0;
    let raf = 0;

    const flush = () => {
      raf = 0;
      if (accX !== 0 || accY !== 0) {
        send({ t: 'move', dx: accX, dy: accY });
        accX = accY = 0;
      }
      if (accScroll !== 0) {
        send({ t: 'scroll', dy: accScroll });
        accScroll = 0;
      }
    };
    const schedule = () => {
      if (!raf) raf = requestAnimationFrame(flush);
    };

    const avg = (list: TouchList) => {
      let x = 0;
      let y = 0;
      for (let i = 0; i < list.length; i++) {
        x += list[i].clientX;
        y += list[i].clientY;
      }
      return { x: x / list.length, y: y / list.length };
    };

    const onStart = (e: TouchEvent) => {
      e.preventDefault();
      const n = e.touches.length;
      const now = performance.now();
      if (n === 1 && mode === 'idle') {
        const t = e.touches[0];
        mode = 'one';
        startT = now;
        startX = lastX = t.clientX;
        startY = lastY = t.clientY;
        moved = false;
        // A second touch shortly after a tap: if the finger moves, a drag starts.
        dragArmed = now - lastTapT < DOUBLE_TAP_MS && Math.hypot(t.clientX - lastTapX, t.clientY - lastTapY) < DOUBLE_TAP_DIST;
      } else if (n === 2 && (mode === 'one' || mode === 'idle') && !dragging) {
        const p = avg(e.touches);
        // A two-finger tap is timed from the first finger.
        if (mode !== 'one') startT = now;
        mode = 'two';
        startX = lastX = p.x;
        startY = lastY = p.y;
        moved = false;
      } else if (n > 2) {
        mode = 'ignore';
      }
    };

    const onMove = (e: TouchEvent) => {
      e.preventDefault();
      if (mode === 'one' && e.touches.length === 1) {
        const t = e.touches[0];
        const dx = t.clientX - lastX;
        const dy = t.clientY - lastY;
        lastX = t.clientX;
        lastY = t.clientY;
        if (!moved && Math.hypot(t.clientX - startX, t.clientY - startY) > TAP_MAX_MOVE) {
          moved = true;
          if (dragArmed && !dragging) {
            dragging = true;
            flush();
            send({ t: 'button', b: 'left', down: true });
          }
        }
        if (moved) {
          accX += dx;
          accY += dy;
          schedule();
        }
      } else if (mode === 'two' && e.touches.length === 2) {
        const p = avg(e.touches);
        const dy = p.y - lastY;
        lastX = p.x;
        lastY = p.y;
        if (!moved && Math.hypot(p.x - startX, p.y - startY) > TAP_MAX_MOVE) moved = true;
        if (moved) {
          accScroll += dy;
          schedule();
        }
      }
    };

    const onEnd = (e: TouchEvent) => {
      e.preventDefault();
      const now = performance.now();
      if (e.touches.length > 0) {
        // From two fingers to one: ignore the rest of the gesture so the cursor doesn't jump.
        if (mode === 'two') {
          if (!moved && now - startT < TAP_MAX_MS + 100) send({ t: 'click', b: 'right' });
          mode = 'ignore';
        }
        return;
      }
      if (mode === 'one') {
        flush();
        if (dragging) {
          send({ t: 'button', b: 'left', down: false });
        } else if (!moved && now - startT < TAP_MAX_MS) {
          send({ t: 'click', b: 'left' });
          lastTapT = now;
          lastTapX = startX;
          lastTapY = startY;
        }
      } else if (mode === 'two') {
        flush();
        if (!moved && now - startT < TAP_MAX_MS + 100) send({ t: 'click', b: 'right' });
      }
      mode = 'idle';
      dragging = false;
      dragArmed = false;
    };

    const onCancel = () => {
      if (dragging) send({ t: 'button', b: 'left', down: false });
      mode = 'idle';
      dragging = false;
      dragArmed = false;
    };

    // Mouse / pen (debugging in a browser on the PC): drag = move, click = click.
    let mouseDown = false;
    let mouseMoved = false;
    const onPointerDown = (e: PointerEvent) => {
      if (e.pointerType === 'touch') return;
      mouseDown = true;
      mouseMoved = false;
      lastX = e.clientX;
      lastY = e.clientY;
    };
    const onPointerMove = (e: PointerEvent) => {
      if (e.pointerType === 'touch' || !mouseDown) return;
      accX += e.clientX - lastX;
      accY += e.clientY - lastY;
      if (Math.abs(accX) + Math.abs(accY) > 2) mouseMoved = true;
      lastX = e.clientX;
      lastY = e.clientY;
      schedule();
    };
    const onPointerUp = (e: PointerEvent) => {
      if (e.pointerType === 'touch') return;
      if (mouseDown && !mouseMoved) send({ t: 'click', b: e.button === 2 ? 'right' : 'left' });
      mouseDown = false;
    };
    const onContext = (e: Event) => e.preventDefault();

    pad.addEventListener('touchstart', onStart, { passive: false });
    pad.addEventListener('touchmove', onMove, { passive: false });
    pad.addEventListener('touchend', onEnd, { passive: false });
    pad.addEventListener('touchcancel', onCancel);
    pad.addEventListener('pointerdown', onPointerDown);
    pad.addEventListener('pointermove', onPointerMove);
    pad.addEventListener('pointerup', onPointerUp);
    pad.addEventListener('contextmenu', onContext);
    return () => {
      if (dragging) send({ t: 'button', b: 'left', down: false });
      cancelAnimationFrame(raf);
      pad.removeEventListener('touchstart', onStart);
      pad.removeEventListener('touchmove', onMove);
      pad.removeEventListener('touchend', onEnd);
      pad.removeEventListener('touchcancel', onCancel);
      pad.removeEventListener('pointerdown', onPointerDown);
      pad.removeEventListener('pointermove', onPointerMove);
      pad.removeEventListener('pointerup', onPointerUp);
      pad.removeEventListener('contextmenu', onContext);
    };
  }, []);

  return (
    <div className="phone sub-screen" style={{ gap: 12 }}>
      <BackHeader title={t.mouse} back="control" backLabel={t.backToControl} onBack={props.onBack} offline={props.offline} />
      <div ref={padRef} role="application" aria-label="Touchpad" className="touchpad">
        <Icon.Hand />
        <span style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
          <span style={{ fontSize: 15, fontWeight: 600, color: 'var(--text-2)' }}>{t.touchpadArea}</span>
          <span className="muted" style={{ fontSize: 13 }}>
            {t.touchpadHint}
          </span>
        </span>
      </div>
    </div>
  );
}
