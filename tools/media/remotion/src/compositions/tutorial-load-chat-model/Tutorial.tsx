import React from 'react';
import {AbsoluteFill, Easing, Img, interpolate, OffthreadVideo, Sequence, staticFile, useCurrentFrame} from 'remotion';
import '../../shared/fonts';
import events from './events.json';
import timeline from './timeline.json';

// Dark theme tokens of the product (src/ContextIndex.Web/wwwroot/css/tokens.css) and the brand mint.
const BG = '#0A0C10';
const MINT = '#5EEAD4';
const TEXT = '#E6E8EE';

// The app window: the recording is 2160 x 1215 (a 1440 x 810 viewport at device scale 1.5), shown at 1600 x 900, centred,
// so a camera zoom up to ~1.3x stays sharp. One CSS pixel of the recorded viewport = K content pixels.
const CONTENT_W = 1600;
const CONTENT_H = 900;
const BAR_H = 36;
const WIN_W = CONTENT_W;
const WIN_H = CONTENT_H + BAR_H;
const WIN_X = (1920 - WIN_W) / 2;
const WIN_Y = (1080 - WIN_H) / 2 + 8;
const K = CONTENT_W / events.viewport.w;
const FPS = events.fps;

const PRE = timeline.pre; // frames of the opening lockup before the clip starts
const CLIP = events.clipFrames;
const TOTAL = timeline.totalFrames;
const ease = Easing.bezier(0.4, 0, 0.2, 1);
const clamp = {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'} as const;

type Seg = {t0: number; t1: number; x0: number; y0: number; x1: number; y1: number};
/** 0..1..0 over [t0, t1] with fade-in fi and fade-out fo, robust for short or instant spans. */
const window01 = (t: number, t0: number, t1: number, fi: number, fo: number) => {
  if (t1 - t0 < 0.05) return 0;
  const a = Math.min(fi, (t1 - t0) / 2);
  const b = Math.min(fo, (t1 - t0) / 2);
  const up = a > 0 ? Math.min(1, Math.max(0, (t - t0) / a)) : t >= t0 ? 1 : 0;
  const down = b > 0 ? Math.min(1, Math.max(0, (t1 - t) / b)) : t <= t1 ? 1 : 0;
  const v = Math.min(up, down);
  return v * v * (3 - 2 * v);
};
const easeInOut = (t: number) => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2);

/** Pointer position (CSS px of the recorded viewport) at clip time t: the logged moves, eased like the recorder moved the mouse. */
const pointerAt = (t: number) => {
  const segs = events.pointer as Seg[];
  let x = segs[0].x0;
  let y = segs[0].y0;
  for (const s of segs) {
    if (t >= s.t1) {
      x = s.x1;
      y = s.y1;
    } else if (t > s.t0) {
      const e = easeInOut((t - s.t0) / Math.max(0.001, s.t1 - s.t0));
      return {x: s.x0 + (s.x1 - s.x0) * e, y: s.y0 + (s.y1 - s.y0) * e};
    } else break;
  }
  return {x, y};
};

type Zoom = {t0: number; t1: number | null; s: number; cx: number; cy: number};

/** The camera for every clip frame: the active zoom target, smoothed (critically damped), so zooms and pans glide. */
const camera: {s: number; cx: number; cy: number}[] = (() => {
  const out = [];
  let s = 1;
  let cx = events.viewport.w / 2;
  let cy = events.viewport.h / 2;
  let vs = 0;
  let vx = 0;
  let vy = 0;
  const w = 5.2; // stiffness: about 0.7 s to settle
  const dt = 1 / FPS;
  for (let f = 0; f < CLIP + 2; f++) {
    const t = f / FPS;
    const z = (events.zoom as Zoom[]).find((z) => t >= z.t0 && t < (z.t1 ?? 1e9));
    const ts = z ? z.s : 1;
    const tx = z ? z.cx : events.viewport.w / 2;
    const ty = z ? z.cy : events.viewport.h / 2;
    const step = (v: number, p: number, target: number) => {
      const a = w * w * (target - p) - 2 * w * v;
      const nv = v + a * dt;
      return [nv, p + nv * dt];
    };
    [vs, s] = step(vs, s, ts);
    [vx, cx] = step(vx, cx, tx);
    [vy, cy] = step(vy, cy, ty);
    out.push({s, cx, cy});
  }
  return out;
})();

/** Transform of the content for a camera: zoom s around (cx, cy), clamped so the view never leaves the recorded page. */
const view = (c: {s: number; cx: number; cy: number}) => {
  const s = Math.max(1, c.s);
  const vw = CONTENT_W / s;
  const vh = CONTENT_H / s;
  const left = Math.min(Math.max(c.cx * K - vw / 2, 0), CONTENT_W - vw);
  const top = Math.min(Math.max(c.cy * K - vh / 2, 0), CONTENT_H - vh);
  return {s, tx: -left * s, ty: -top * s};
};

const Backdrop: React.FC = () => (
  <AbsoluteFill style={{background: BG}}>
    <AbsoluteFill
      style={{
        background:
          'radial-gradient(60% 65% at 18% 12%, rgba(94,234,212,0.10), transparent 70%), radial-gradient(55% 60% at 85% 92%, rgba(167,139,250,0.10), transparent 70%)',
      }}
    />
    <AbsoluteFill
      style={{
        backgroundImage:
          'linear-gradient(rgba(230,232,238,0.03) 1px, transparent 1px), linear-gradient(90deg, rgba(230,232,238,0.03) 1px, transparent 1px)',
        backgroundSize: '64px 64px',
        backgroundPosition: '32px 28px',
        maskImage: 'radial-gradient(75% 75% at 50% 50%, black, transparent 90%)',
        WebkitMaskImage: 'radial-gradient(75% 75% at 50% 50%, black, transparent 90%)',
      }}
    />
    <AbsoluteFill style={{background: 'radial-gradient(120% 95% at 50% 50%, transparent 60%, rgba(0,0,0,0.5) 100%)'}} />
  </AbsoluteFill>
);

const Lockup: React.FC<{opacity: number; scale: number}> = ({opacity, scale}) => (
  <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', opacity}}>
    <Img src={staticFile('brand/contextindex-lockup-horizontal-dark.svg')} style={{width: 760, height: 'auto', transform: `scale(${scale})`}} />
  </AbsoluteFill>
);

/** The mouse pointer: a classic arrow, white with a dark edge, pressed slightly on a click. */
const Pointer: React.FC<{x: number; y: number; press: number; scale: number}> = ({x, y, press, scale}) => (
  <svg
    width={30}
    height={30}
    viewBox="0 0 24 24"
    style={{
      position: 'absolute',
      left: x,
      top: y,
      transform: `translate(-3px, -2px) scale(${(1 - 0.12 * press) / scale})`,
      transformOrigin: '3px 2px',
      filter: 'drop-shadow(0 2px 3px rgba(0,0,0,0.55))',
      overflow: 'visible',
    }}
  >
    <path d="M3 2 L3 19.5 L7.6 15.4 L10.6 22 L13.6 20.7 L10.7 14.2 L16.8 14.2 Z" fill="#FFFFFF" stroke="#11151C" strokeWidth={1.4} strokeLinejoin="round" />
  </svg>
);

const Content: React.FC = () => {
  const f = useCurrentFrame();
  const cf = Math.min(Math.max(f - PRE, 0), CLIP); // clip frame
  const t = cf / FPS;
  const cam = view(camera[Math.min(cf, camera.length - 1)]);
  const p = pointerAt(t);
  const clicks = events.clicks.filter((c) => t >= c.t - 0.05 && t < c.t + 0.7);
  const press = events.clicks.reduce((m, c) => Math.max(m, interpolate(t, [c.t - 0.08, c.t, c.t + 0.16], [0, 1, 0], clamp)), 0);
  const pointerOpacity = interpolate(t, [0.2, 0.8], [0, 1], clamp) * interpolate(cf, [CLIP - 40, CLIP - 10], [1, 0], clamp);
  return (
    <div
      style={{
        position: 'absolute',
        left: 0,
        top: 0,
        width: CONTENT_W,
        height: CONTENT_H,
        transformOrigin: '0 0',
        transform: `translate(${cam.tx}px, ${cam.ty}px) scale(${cam.s})`,
      }}
    >
      <Sequence from={PRE} layout="none">
        <OffthreadVideo src={staticFile('clip.mp4')} muted style={{width: CONTENT_W, height: CONTENT_H, display: 'block'}} />
      </Sequence>
      {/* Gentle highlight: a soft dim around the element and a mint ring, faded in and out. */}
      {events.focus.map((r, i) => {
        const t1 = r.t1 ?? t + 1;
        const o = window01(t, r.t0, t1 + 0.05, 0.35, 0.3);
        if (o <= 0) return null;
        return (
          <div
            key={i}
            style={{
              position: 'absolute',
              left: r.x * K,
              top: r.y * K,
              width: r.w * K,
              height: r.h * K,
              borderRadius: r.radius * K,
              opacity: o,
              boxShadow: `0 0 0 2.5px ${MINT}, 0 0 22px 4px rgba(94,234,212,0.35), 0 0 0 4000px rgba(5,7,10,0.22)`,
            }}
          />
        );
      })}
      {clicks.map((c, i) => {
        const k = (t - c.t) / 0.65;
        if (k < 0) return null;
        const r = interpolate(k, [0, 1], [6, 38], {...clamp, easing: Easing.out(Easing.cubic)});
        return (
          <div
            key={i}
            style={{
              position: 'absolute',
              left: c.x * K - r,
              top: c.y * K - r,
              width: 2 * r,
              height: 2 * r,
              borderRadius: '50%',
              border: `${2.5 / cam.s}px solid ${MINT}`,
              background: 'rgba(94,234,212,0.18)',
              opacity: interpolate(k, [0, 1], [0.85, 0], clamp),
            }}
          />
        );
      })}
      <div style={{opacity: pointerOpacity}}>
        <Pointer x={p.x * K} y={p.y * K} press={press} scale={cam.s} />
      </div>
    </div>
  );
};

/** The small step label centred above the window. */
const StepLabel: React.FC = () => {
  const f = useCurrentFrame();
  const t = (f - PRE) / FPS;
  return (
    <>
      {events.labels.map((l, i) => {
        const t1 = l.t1 ?? CLIP / FPS;
        const o = window01(t, l.t0, t1, 0.4, 0.3);
        if (o <= 0) return null;
        const [num, ...rest] = l.text.split(' · ');
        return (
          <div
            key={i}
            style={{
              position: 'absolute',
              top: 14,
              left: 0,
              right: 0,
              display: 'flex',
              justifyContent: 'center',
              opacity: o,
              transform: `translateY(${(1 - o) * -6}px)`,
            }}
          >
            <div
              style={{
                display: 'flex',
                alignItems: 'center',
                gap: 10,
                padding: '6px 16px 6px 8px',
                borderRadius: 999,
                background: 'rgba(230,232,238,0.06)',
                border: '1px solid rgba(230,232,238,0.12)',
                fontFamily: 'Inter',
                fontSize: 19,
                fontWeight: 500,
                color: TEXT,
                letterSpacing: 0.1,
              }}
            >
              <span
                style={{
                  display: 'inline-flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  width: 26,
                  height: 26,
                  borderRadius: 13,
                  background: 'rgba(94,234,212,0.16)',
                  color: MINT,
                  fontFamily: 'Space Grotesk',
                  fontWeight: 600,
                  fontSize: 15,
                }}
              >
                {num}
              </span>
              {rest.join(' · ')}
            </div>
          </div>
        );
      })}
    </>
  );
};


/** While a long wait plays faster (scripts/retime.py), a small fast-forward badge at the window's top right says so. */
const SpeedBadge: React.FC = () => {
  const f = useCurrentFrame();
  const t = (f - PRE) / FPS;
  const spans = ((events as {speed?: {t0: number; t1: number; factor: number}[]}).speed ?? []);
  return (
    <>
      {spans.map((s, i) => {
        const o = window01(t, s.t0 - 0.2, s.t1 + 0.2, 0.35, 0.35);
        if (o <= 0) return null;
        return (
          <div
            key={i}
            style={{
              position: 'absolute',
              top: 22,
              right: WIN_X,
              opacity: o,
              display: 'flex',
              alignItems: 'center',
              gap: 8,
              padding: '5px 12px',
              borderRadius: 999,
              background: 'rgba(230,232,238,0.06)',
              border: '1px solid rgba(230,232,238,0.12)',
              fontFamily: 'Inter',
              fontSize: 16,
              fontWeight: 500,
              color: '#A9B1C2',
            }}
          >
            <svg width={18} height={12} viewBox="0 0 18 12">
              <path d="M1 1 L8 6 L1 11 Z M9 1 L16 6 L9 11 Z" fill={MINT} />
            </svg>
            {`${Math.round(s.factor * 2) / 2}× speed`}
          </div>
        );
      })}
    </>
  );
};

const Window: React.FC = () => {
  const f = useCurrentFrame();
  const end = PRE + CLIP;
  const opacity = interpolate(f, [PRE - 20, PRE, end - 16, end + 4], [0, 1, 1, 0], {...clamp, easing: ease});
  const scale = interpolate(f, [PRE - 20, PRE], [0.985, 1], {...clamp, easing: ease});
  if (opacity <= 0) return null;
  return (
    <div
      style={{
        position: 'absolute',
        left: WIN_X,
        top: WIN_Y,
        width: WIN_W,
        height: WIN_H,
        opacity,
        transform: `scale(${scale})`,
        borderRadius: 14,
        overflow: 'hidden',
        background: BG,
        boxShadow: '0 0 0 1px rgba(230,232,238,0.10), 0 30px 90px rgba(0,0,0,0.6), 0 0 120px rgba(94,234,212,0.06)',
      }}
    >
      <div
        style={{
          height: BAR_H,
          background: '#0E1117',
          borderBottom: '1px solid #1C2130',
          display: 'flex',
          alignItems: 'center',
          gap: 8,
          paddingLeft: 16,
          boxSizing: 'border-box',
        }}
      >
        {[0, 1, 2].map((i) => (
          <div key={i} style={{width: 12, height: 12, borderRadius: 6, background: '#2A3244'}} />
        ))}
      </div>
      <div style={{position: 'relative', width: CONTENT_W, height: CONTENT_H, overflow: 'hidden'}}>
        <Content />
      </div>
    </div>
  );
};

export const Tutorial: React.FC = () => {
  const f = useCurrentFrame();
  const end = PRE + CLIP;
  const openOpacity = interpolate(f, [0, 18, PRE - 22, PRE - 4], [0, 1, 1, 0], {...clamp, easing: ease});
  const openScale = interpolate(f, [0, PRE], [0.975, 1], {...clamp, easing: Easing.out(Easing.cubic)});
  const closeOpacity = interpolate(f, [end - 6, end + 14], [0, 1], {...clamp, easing: ease});
  const closeScale = interpolate(f, [end, TOTAL], [0.985, 1], {...clamp, easing: Easing.out(Easing.cubic)});
  const black = interpolate(f, [TOTAL - 22, TOTAL - 1], [0, 1], clamp);
  return (
    <AbsoluteFill style={{background: BG}}>
      <Backdrop />
      {f < PRE && <Lockup opacity={openOpacity} scale={openScale} />}
      <StepLabel />
      <SpeedBadge />
      <Window />
      {f >= end - 6 && <Lockup opacity={closeOpacity} scale={closeScale} />}
      <AbsoluteFill style={{background: '#000', opacity: black}} />
    </AbsoluteFill>
  );
};
