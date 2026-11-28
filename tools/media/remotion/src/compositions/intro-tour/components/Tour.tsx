// The building blocks of the intro tour's product scenes, in v2's layout: the caption column on the left (shared Caption), the product
// on the right in a browser window tilted in 3D (shared Window + Shot), detail cards that fly in over it, and highlight rings. Every
// UI pixel is a capture of the current build (public/intro-tour/shots/*.webp, scripts/intro-tour/prepare-assets.py); the overlays are
// brand graphics only.
import React from 'react';
import {AbsoluteFill, Img, staticFile} from 'remotion';
import {easeCard, mix, progress} from '../../../shared/anim';
import {Shot, TITLE_BAR, Window, type Camera} from '../../../shared/components/Window';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C} from '../../../shared/theme';
import {SHOTS, type ShotName} from '../shots';

export type Box = {left: number; top: number; right: number; bottom: number};

/** v2's stage: perspective for the tilted windows. */
export const Stage: React.FC<{children: React.ReactNode}> = ({children}) => <AbsoluteFill style={{perspective: 2400}}>{children}</AbsoluteFill>;

/**
 * The product window on the right (v2: left 770, tilted -24° → -13° around its left edge). `cam` moves over the capture in capture
 * pixels; `back` pushes the window back and dims it while a card is in front; `children` are overlays in capture pixels.
 */
export const ProductWindow: React.FC<{
  shot: ShotName;
  url: string;
  enter: number;
  drift: number;
  cam: Camera;
  back?: number;
  left?: number;
  top?: number;
  width?: number;
  height?: number;
  from?: 'right' | 'bottom';
  children?: React.ReactNode;
}> = ({shot, url, enter, drift, cam, back = 0, left = 770, top = 140, width = 1060, height = 800, from = 'right', children}) => {
  const s = SHOTS[shot];
  const side = from === 'right';
  return (
    <Window
      width={width}
      height={height}
      url={url}
      glow={enter * (1 - back)}
      style={{
        left,
        top,
        opacity: enter * (1 - 0.55 * back),
        filter: back > 0.01 ? `blur(${back * 1.6}px)` : undefined,
        transform:
          `translate3d(${side ? (1 - enter) * 420 - drift * 24 : 0}px, ${side ? 0 : (1 - enter) * 140}px, ${-back * 240}px) ` +
          `rotateY(${mix(side ? -24 : -16, side ? -13 : -9, enter) + drift * 4}deg) rotateX(${mix(side ? 8 : 10, 4, enter)}deg)`,
        transformOrigin: '0% 50%',
      }}
    >
      <Shot src={s.file} w={s.w} h={s.h} viewW={width} viewH={height - TITLE_BAR} cam={cam}>
        {children}
      </Shot>
    </Window>
  );
};

/**
 * A detail capture as a floating card (the B2 card curve of the motion gallery): rises from below with a blur, lands, and drifts.
 * `reveal` (0 → 1) wipes the card in from the top (a streamed answer); `crop` shows only part of the capture (capture pixels).
 */
export const Card: React.FC<{
  shot: ShotName;
  at: number;
  x: number;
  y: number;
  width: number;
  crop?: Box;
  reveal?: number;
  out?: number;
  tilt?: number;
  glow?: 'accent' | 'violet';
  children?: React.ReactNode;
}> = ({shot, at, x, y, width, crop, reveal = 1, out = 0, tilt = -6, glow = 'accent', children}) => {
  const f = useSceneFrame();
  const s = SHOTS[shot];
  const box = crop ?? {left: 0, top: 0, right: s.w, bottom: s.h};
  const k = width / (box.right - box.left);
  const height = (box.bottom - box.top) * k;
  const p = progress(f, at, 22, easeCard) * (1 - out);
  if (p <= 0.001) return null;
  const halo = glow === 'accent' ? 'rgba(94,234,212,0.16)' : 'rgba(167,139,250,0.18)';
  return (
    <div
      style={{
        position: 'absolute',
        left: x,
        top: y,
        width,
        height,
        borderRadius: 18,
        overflow: 'hidden',
        background: C.surface,
        // A teal-tinted edge: the dark captures need it to stand out from the dark window behind them.
        border: '1px solid rgba(94,234,212,0.28)',
        boxShadow: `0 50px 120px rgba(0,0,0,0.62), 0 16px 36px rgba(0,0,0,0.4), 0 0 80px ${halo}`,
        opacity: p,
        transform: `translateY(${(1 - p) * 70}px) scale(${0.94 + 0.06 * p}) rotateY(${tilt * (1 - 0.4 * p)}deg)`,
        filter: p < 0.99 ? `blur(${(1 - p) * 8}px)` : undefined,
        clipPath: reveal < 1 ? `inset(0 0 ${(1 - reveal) * 100}% 0 round 18px)` : undefined,
      }}
    >
      <div style={{position: 'absolute', left: -box.left * k, top: -box.top * k, width: s.w * k, height: s.h * k}}>
        <Img src={staticFile(s.file)} style={{width: s.w * k, height: s.h * k, display: 'block'}} />
      </div>
      {/* Overlays in display pixels of the card (rings, the caret). */}
      {children}
    </div>
  );
};

/** v2's highlight ring (capture or card pixels): lands slightly larger and settles, with a teal glow. */
export const Ring: React.FC<{box: Box; p: number; radius?: number; pad?: number; width?: number}> = ({box, p, radius = 26, pad = 10, width = 5}) =>
  p <= 0.001 ? null : (
    <div
      style={{
        position: 'absolute',
        left: box.left - pad,
        top: box.top - pad,
        width: box.right - box.left + 2 * pad,
        height: box.bottom - box.top + 2 * pad,
        borderRadius: radius,
        border: `${width}px solid ${C.accent}`,
        boxShadow: `0 0 50px rgba(94,234,212,${0.5 * p}), inset 0 0 30px rgba(94,234,212,${0.12 * p})`,
        opacity: p,
        transform: `scale(${1.04 - 0.04 * p})`,
        pointerEvents: 'none',
      }}
    />
  );

/** The scene clock and the usual curves: entrance, drift over the whole scene. */
export const useTour = (duration: number) => {
  const f = useSceneFrame();
  return {f, enter: progress(f, 0, 30), drift: progress(f, 0, duration, (x) => x)};
};
