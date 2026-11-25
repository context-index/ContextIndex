import React from 'react';
import {AbsoluteFill, interpolate, useCurrentFrame} from 'remotion';
import {easeInOut} from '../anim';

/** Wraps one scene: fades in, and at the end fades out with a slight push and blur, so neighbouring scenes cross-dissolve. */
export const Scene: React.FC<{duration: number; fadeIn?: number; fadeOut?: number; children: React.ReactNode}> = ({
  duration,
  fadeIn = 10,
  fadeOut = 10,
  children,
}) => {
  const f = useCurrentFrame();
  const inP = fadeIn > 0 ? interpolate(f, [0, fadeIn], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}) : 1;
  const outP =
    fadeOut > 0
      ? interpolate(f, [duration - fadeOut, duration], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: easeInOut})
      : 0;
  return (
    <AbsoluteFill
      style={{
        opacity: inP * (1 - outP),
        transform: `scale(${1 + outP * 0.025})`,
        filter: outP > 0 ? `blur(${outP * 4}px)` : undefined,
      }}
    >
      {children}
    </AbsoluteFill>
  );
};
