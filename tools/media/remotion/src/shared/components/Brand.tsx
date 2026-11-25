import React from 'react';
import {Easing, interpolate} from 'remotion';
import {LOCKUP, MARK} from '../brand';
import {easeInOut, easeOut} from '../anim';
import {C} from '../theme';

type MarkParts = {frame: number; lines: [number, number, number]; dot: number};

/**
 * A6 "Assemble" of the motion gallery, driven by a frame count instead of a CSS loop:
 * the frame draws, the three index lines follow one after another, the dot lands with a small overshoot.
 * `t` is the frame since the start of the build, `T` the length of the build (the gallery's 2.8 s cycle without its hold and fade).
 */
export const assemble = (t: number, T: number): MarkParts => {
  const p = (a: number, b: number, easing: (x: number) => number = Easing.bezier(0.2, 0.7, 0.3, 1)) =>
    interpolate(t, [a * T, b * T], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing});
  const dot = interpolate(t, [0.54 * T, 0.62 * T, 0.7 * T], [0, 1.3, 1], {
    extrapolateLeft: 'clamp',
    extrapolateRight: 'clamp',
    easing: Easing.out(Easing.quad),
  });
  return {frame: p(0, 0.3, easeInOut), lines: [p(0.24, 0.42), p(0.3, 0.48), p(0.36, 0.54)], dot};
};

const MarkPaths: React.FC<{parts: MarkParts; sparkle?: boolean}> = ({parts, sparkle}) => (
  <>
    <path
      d={MARK.frame}
      stroke={C.accent}
      strokeWidth={6}
      strokeLinecap="round"
      pathLength={100}
      strokeDasharray="100 100"
      strokeDashoffset={100 - 100 * parts.frame}
      opacity={parts.frame > 0.001 ? 1 : 0}
    />
    {MARK.lines.map((d, i) => (
      <path
        key={d}
        d={d}
        stroke={C.text}
        strokeWidth={4}
        strokeLinecap="round"
        pathLength={100}
        strokeDasharray="100 100"
        strokeDashoffset={100 - 100 * parts.lines[i]}
        opacity={parts.lines[i] > 0.001 ? 1 : 0}
      />
    ))}
    {sparkle ? (
      <path
        d={MARK.sparkle}
        fill={C.accent2}
        transform={`translate(46 40.5) scale(${parts.dot}) translate(-46 -40.5)`}
      />
    ) : (
      <circle
        cx={MARK.dot.cx}
        cy={MARK.dot.cy}
        r={MARK.dot.r}
        fill={C.accent2}
        transform={`translate(${MARK.dot.cx} ${MARK.dot.cy}) scale(${parts.dot}) translate(${-MARK.dot.cx} ${-MARK.dot.cy})`}
      />
    )}
  </>
);

export const FULL: MarkParts = {frame: 1, lines: [1, 1, 1], dot: 1};

/** The mark alone (or the assistant mark with `sparkle`). */
export const Mark: React.FC<{size: number; parts?: MarkParts; sparkle?: boolean; style?: React.CSSProperties}> = ({
  size,
  parts = FULL,
  sparkle,
  style,
}) => (
  <svg viewBox="0 0 64 64" width={size} height={size} fill="none" style={style} aria-label="ContextIndex">
    <MarkPaths parts={parts} sparkle={sparkle} />
  </svg>
);

/**
 * The horizontal lockup (mark + wordmark outlines of docs/brand). `shift` moves the mark from the centre of the lockup (0)
 * to its home position (1); `reveal` wipes the wordmark in from the left.
 */
export const Lockup: React.FC<{height: number; parts?: MarkParts; shift?: number; reveal?: number; id: string}> = ({
  height,
  parts = FULL,
  shift = 1,
  reveal = 1,
  id,
}) => {
  const width = (height * LOCKUP.width) / LOCKUP.height;
  const centreOffset = LOCKUP.width / 2 - 32;
  const wordW = LOCKUP.width - LOCKUP.wordmarkLeft + 2;
  const r = easeOut(Math.min(1, Math.max(0, reveal)));
  return (
    <svg viewBox={`0 0 ${LOCKUP.width} ${LOCKUP.height}`} width={width} height={height} fill="none" style={{overflow: 'visible'}}>
      <defs>
        <clipPath id={`${id}-clip`}>
          <rect x={LOCKUP.wordmarkLeft - 2} y={-10} width={wordW * r} height={84} />
        </clipPath>
      </defs>
      <g transform={`translate(${(1 - shift) * centreOffset} 0)`}>
        <MarkPaths parts={parts} />
      </g>
      <g clipPath={`url(#${id}-clip)`} opacity={reveal > 0 ? 1 : 0}>
        <g transform={`translate(${(1 - r) * -10} 0)`}>
          <path fill={C.text} d={LOCKUP.context} />
          <path fill={C.accent} d={LOCKUP.index} />
        </g>
      </g>
    </svg>
  );
};
