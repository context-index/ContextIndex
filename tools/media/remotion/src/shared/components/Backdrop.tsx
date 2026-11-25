import React from 'react';
import {AbsoluteFill, useCurrentFrame} from 'remotion';
import {C} from '../theme';

/** Persistent background of the whole video: brand ink, two slow brand glows, a faint grid (as on the docs backdrop), a vignette. */
export const Backdrop: React.FC = () => {
  const f = useCurrentFrame();
  const t = f / 30;
  const mx = 24 + Math.sin(t * 0.35) * 6;
  const my = 22 + Math.cos(t * 0.3) * 5;
  const vx = 80 + Math.cos(t * 0.28) * 6;
  const vy = 82 + Math.sin(t * 0.33) * 5;
  return (
    <AbsoluteFill style={{background: C.bg}}>
      <AbsoluteFill
        style={{
          background: `radial-gradient(55% 60% at ${mx}% ${my}%, rgba(94,234,212,0.11), transparent 70%),
             radial-gradient(50% 55% at ${vx}% ${vy}%, rgba(167,139,250,0.11), transparent 70%)`,
        }}
      />
      <AbsoluteFill
        style={{
          backgroundImage:
            'linear-gradient(rgba(230,232,238,0.035) 1px, transparent 1px), linear-gradient(90deg, rgba(230,232,238,0.035) 1px, transparent 1px)',
          backgroundSize: '64px 64px',
          backgroundPosition: `${-f * 0.25}px ${-f * 0.12}px`,
          maskImage: 'radial-gradient(70% 70% at 50% 45%, black, transparent 85%)',
          WebkitMaskImage: 'radial-gradient(70% 70% at 50% 45%, black, transparent 85%)',
        }}
      />
      <AbsoluteFill style={{background: 'radial-gradient(120% 90% at 50% 50%, transparent 55%, rgba(0,0,0,0.55) 100%)'}} />
    </AbsoluteFill>
  );
};
