import React from 'react';
import {spring, useVideoConfig} from 'remotion';
import {useSceneFrame} from './Pace';
import {C, FONT} from '../theme';

export type Line = string | {text: string; accent?: boolean};

const rise = (frame: number, fps: number) => spring({frame, fps, config: {damping: 200, mass: 0.7, stiffness: 120}});

const Reveal: React.FC<{at: number; children: React.ReactNode; style?: React.CSSProperties}> = ({at, children, style}) => {
  const f = useSceneFrame();
  const {fps} = useVideoConfig();
  const p = rise(f - at, fps);
  return (
    <div style={{opacity: p, transform: `translateY(${(1 - p) * 34}px)`, filter: p < 0.99 ? `blur(${(1 - p) * 10}px)` : undefined, ...style}}>
      {children}
    </div>
  );
};

/** Scene caption: a small mono kicker, a display headline (one line in the brand accent) and an optional sub line. */
export const Caption: React.FC<{
  kicker: string;
  index: number;
  lines: Line[];
  sub?: string;
  start?: number;
  top?: number;
  left?: number;
  width?: number;
  size?: number;
  children?: React.ReactNode;
}> = ({kicker, index, lines, sub, start = 6, top = 0, left = 110, width = 660, size = 66, children}) => (
  <div
    style={{
      position: 'absolute',
      left,
      top,
      bottom: 0,
      width,
      display: 'flex',
      flexDirection: 'column',
      justifyContent: 'center',
      gap: 0,
    }}
  >
    <Reveal at={start}>
      <div style={{display: 'flex', alignItems: 'center', gap: 14, marginBottom: 26}}>
        <span style={{font: `600 18px ${FONT.mono}`, color: C.accent, letterSpacing: '0.12em'}}>{String(index).padStart(2, '0')}</span>
        <span style={{width: 34, height: 1.5, background: C.accentSoftBorder}} />
        <span style={{font: `600 18px ${FONT.mono}`, color: C.text2, letterSpacing: '0.14em', textTransform: 'uppercase'}}>{kicker}</span>
      </div>
    </Reveal>
    {lines.map((l, i) => {
      const line = typeof l === 'string' ? {text: l} : l;
      return (
        <Reveal key={line.text} at={start + 4 + i * 5}>
          <div
            style={{
              font: `600 ${size}px/1.08 ${FONT.display}`,
              letterSpacing: '-0.035em',
              color: line.accent ? C.accent : C.textStrong,
              whiteSpace: 'nowrap',
            }}
          >
            {line.text}
          </div>
        </Reveal>
      );
    })}
    {sub ? (
      <Reveal at={start + 6 + lines.length * 5}>
        <div style={{font: `400 27px/1.45 ${FONT.ui}`, color: C.text2, marginTop: 28, maxWidth: width - 40}}>{sub}</div>
      </Reveal>
    ) : null}
    {children}
  </div>
);

export {Reveal};
