import React from 'react';
import {AbsoluteFill} from 'remotion';
import {mix} from '../../../shared/anim';
import {C, FONT} from '../../../shared/theme';
import {Reveal} from '../../../shared/components/Caption';
import {TITLE_BAR, Window} from '../../../shared/components/Window';

/**
 * v5 layout: the product window sits in the middle of the frame (1560 × 880, 180 px left and right, 100 px top and bottom),
 * with v2's window frame, entrance tilt and glow. The scene label (v2's kicker) sits centred in the top margin.
 */
export const WIN = {w: 1560, h: 880, x: 180, y: 100};
export const VIEW = {w: WIN.w, h: WIN.h - TITLE_BAR};

export const Stage: React.FC<{children: React.ReactNode}> = ({children}) => (
  <AbsoluteFill style={{perspective: 2400, perspectiveOrigin: '50% 50%'}}>{children}</AbsoluteFill>
);

/**
 * The centred product window. `enter` 0 → 1 is the entrance (slides in from `from`, the tilt settles to a near-frontal pose);
 * `drift` 0 → 1 runs over the whole scene (a slow orbit of about one degree); `back` 0 → 1 pushes the window back and dims it
 * while a card is in front (v2's chat and models scenes).
 */
export const ProductWindow: React.FC<{
  url: string;
  enter: number;
  drift: number;
  back?: number;
  from?: 'left' | 'right' | 'bottom';
  children: React.ReactNode;
}> = ({url, enter, drift, back = 0, from = 'right', children}) => {
  const dir = from === 'left' ? -1 : 1;
  const side = from === 'bottom' ? 0 : dir;
  const tx = (1 - enter) * 320 * side;
  const ty = (1 - enter) * (from === 'bottom' ? 160 : 40);
  const ry = mix(-16 * side, 0, enter) + (drift - 0.5) * 2.2 * (side || 1);
  const rx = mix(from === 'bottom' ? 12 : 7, 2, enter) - drift * 0.8;
  return (
    <Window
      width={WIN.w}
      height={WIN.h}
      url={url}
      glow={enter * (1 - back) * 0.9}
      style={{
        left: WIN.x,
        top: WIN.y,
        opacity: enter * (1 - 0.62 * back),
        filter: back > 0 ? `blur(${back * 1.5}px)` : undefined,
        transform: `translate3d(${tx}px, ${ty}px, ${-back * 260}px) rotateY(${ry}deg) rotateX(${rx}deg)`,
        transformOrigin: '50% 50%',
      }}
    >
      {children}
    </Window>
  );
};

/** v2's scene kicker (index, hairline, label), centred above the window. */
export const Kicker: React.FC<{index: number; label: string; at?: number}> = ({index, label, at = 4}) => (
  <div style={{position: 'absolute', left: 0, right: 0, top: 30, display: 'flex', justifyContent: 'center'}}>
    <Reveal at={at}>
      <div style={{display: 'flex', alignItems: 'center', gap: 14}}>
        <span style={{font: `600 18px ${FONT.mono}`, color: C.accent, letterSpacing: '0.12em'}}>{String(index).padStart(2, '0')}</span>
        <span style={{width: 34, height: 1.5, background: C.accentSoftBorder}} />
        <span style={{font: `600 18px ${FONT.mono}`, color: C.text2, letterSpacing: '0.14em', textTransform: 'uppercase'}}>{label}</span>
      </div>
    </Reveal>
  </div>
);

export type Box = {left: number; top: number; right: number; bottom: number};

/** v2's highlight ring around a region of a capture (capture pixels; placed inside a Shot so it moves with the camera). */
export const Ring: React.FC<{box: Box; p: number; radius?: number; pad?: number; width?: number}> = ({box, p, radius = 30, pad = 10, width = 5}) =>
  p <= 0 ? null : (
    <div
      style={{
        position: 'absolute',
        left: box.left - pad,
        top: box.top - pad,
        width: box.right - box.left + 2 * pad,
        height: box.bottom - box.top + 2 * pad,
        borderRadius: radius,
        border: `${width}px solid ${C.accent}`,
        boxShadow: `0 0 60px rgba(94,234,212,${0.45 * p}), inset 0 0 40px rgba(94,234,212,${0.12 * p})`,
        opacity: p,
        transform: `scale(${1.03 - 0.03 * p})`,
      }}
    />
  );

/** A floating card in front of the window (v2's chat, graph and meter cards). */
export const FrontCard: React.FC<{p: number; drift: number; style: React.CSSProperties; children: React.ReactNode}> = ({p, drift, style, children}) =>
  p <= 0 ? null : (
    <div
      style={{
        position: 'absolute',
        borderRadius: 24,
        background: 'rgba(15,18,24,0.97)',
        border: `1px solid ${C.borderStrong}`,
        boxShadow: '0 60px 140px rgba(0,0,0,0.7), 0 0 90px rgba(94,234,212,0.08)',
        opacity: p,
        transform: `translateY(${(1 - p) * 60 - drift * 10}px) scale(${0.95 + 0.05 * p})`,
        filter: p < 1 ? `blur(${(1 - p) * 8}px)` : undefined,
        ...style,
      }}
    >
      {children}
    </div>
  );
