import React from 'react';
import {AbsoluteFill, Easing, Img, interpolate, OffthreadVideo, Sequence, staticFile, useCurrentFrame} from 'remotion';
import timeline from './timeline.json';

// Dark theme tokens of the product (src/ContextIndex.Web/wwwroot/css/tokens.css).
const BG = '#0A0C10';

// The app window: the recordings are 1728 x 972 (a 1440 x 810 viewport at device scale 1.2), shown 1:1, centered.
const CONTENT_W = 1728;
const CONTENT_H = 972;
const BAR_H = 36;
const WIN_W = CONTENT_W;
const WIN_H = CONTENT_H + BAR_H;
const WIN_X = (1920 - WIN_W) / 2;
const WIN_Y = (1080 - WIN_H) / 2;

const XFADE = 15; // frames of a cross-dissolve between two scenes
const LEAD = 18; // a scene's picture arrives this many frames before its line starts

type LineId = (typeof timeline.lines)[number]['id'];
const line = (id: LineId) => timeline.lines.find((l) => l.id === id)!;

// The product scenes in order: the clip recorded from the running app and where in the clip the scene starts (seconds).
const SCENES: {id: LineId; clip: string; offset: number}[] = [
  {id: 'overview', clip: 'clips/overview.mp4', offset: 0},
  {id: 'indexing', clip: 'clips/indexing.mp4', offset: 0},
  {id: 'search', clip: 'clips/search.mp4', offset: 0},
  {id: 'graph', clip: 'clips/graph.mp4', offset: 0},
  {id: 'impact', clip: 'clips/impact.mp4', offset: 0},
  {id: 'chat', clip: 'clips/chat.mp4', offset: 0},
  {id: 'mcp', clip: 'clips/mcp.mp4', offset: 0},
  {id: 'hardware', clip: 'clips/hardware.mp4', offset: 0},
];

const starts = SCENES.map((s) => line(s.id).start - LEAD);
const closeStart = line('close').start - LEAD;
const productStart = starts[0];
const productEnd = closeStart + XFADE;

const ease = Easing.bezier(0.4, 0, 0.2, 1);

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

/** The brand lockup, centered. `appear` is the frame it starts to fade in. */
const Lockup: React.FC<{opacity: number; scale: number}> = ({opacity, scale}) => (
  <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', opacity}}>
    <Img
      src={staticFile('brand/contextindex-lockup-horizontal-dark.svg')}
      style={{width: 820, height: 'auto', transform: `scale(${scale})`}}
    />
  </AbsoluteFill>
);

/** One recorded clip inside the window, cross-dissolved in over XFADE frames from its start. */
const Clip: React.FC<{src: string; from: number; to: number; offset: number}> = ({src, from, to, offset}) => {
  const f = useCurrentFrame();
  if (f < from || f >= to) return null;
  const opacity = interpolate(f, [from, from + XFADE], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  return (
    <AbsoluteFill style={{opacity}}>
      <Sequence from={from} durationInFrames={to - from} layout="none">
        <OffthreadVideo src={staticFile(src)} muted startFrom={Math.round(offset * 30)} style={{width: CONTENT_W, height: CONTENT_H}} />
      </Sequence>
    </AbsoluteFill>
  );
};

const Window: React.FC = () => {
  const f = useCurrentFrame();
  const opacity = interpolate(f, [productStart, productStart + 18, productEnd - 18, productEnd], [0, 1, 1, 0], {
    extrapolateLeft: 'clamp',
    extrapolateRight: 'clamp',
    easing: ease,
  });
  const scale = interpolate(f, [productStart, productStart + 18], [0.985, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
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
      <div style={{position: 'relative', width: CONTENT_W, height: CONTENT_H}}>
        {SCENES.map((s, i) => (
          <Clip key={s.id} src={s.clip} offset={s.offset} from={starts[i]} to={(i + 1 < SCENES.length ? starts[i + 1] : closeStart) + XFADE} />
        ))}
      </div>
    </div>
  );
};

export const Intro: React.FC = () => {
  const f = useCurrentFrame();
  const total = timeline.totalFrames;
  // Opening: the lockup fades in, holds while "This is ContextIndex." is spoken, and dissolves into the product.
  const openOpacity = interpolate(f, [0, 24, productStart, productStart + 18], [0, 1, 1, 0], {
    extrapolateLeft: 'clamp',
    extrapolateRight: 'clamp',
    easing: ease,
  });
  const openScale = interpolate(f, [0, productStart + 18], [0.975, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.out(Easing.cubic)});
  // Close: the product dissolves into the lockup, which holds and fades to black at the very end.
  const closeOpacity = interpolate(f, [closeStart, closeStart + 18], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: ease});
  const closeScale = interpolate(f, [closeStart, total], [0.985, 1.0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.out(Easing.cubic)});
  const black = interpolate(f, [total - 24, total - 1], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  return (
    <AbsoluteFill style={{background: BG}}>
      <Backdrop />
      {f < productStart + 18 && <Lockup opacity={openOpacity} scale={openScale} />}
      <Window />
      {f >= closeStart && <Lockup opacity={closeOpacity} scale={closeScale} />}
      <AbsoluteFill style={{background: '#000', opacity: black}} />
    </AbsoluteFill>
  );
};
