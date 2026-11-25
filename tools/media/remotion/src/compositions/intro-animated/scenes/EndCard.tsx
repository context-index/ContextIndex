import React from 'react';
import {AbsoluteFill, interpolate} from 'remotion';
import {progress} from '../../../shared/anim';
import {assemble, Lockup} from '../../../shared/components/Brand';
import {useSceneFrame} from '../../../shared/components/Pace';

/** The lockup builds once more (faster) and holds; no line of text (the narration says it), no URL (no site yet). */
export const EndCard: React.FC = () => {
  const f = useSceneFrame();
  const parts = assemble(f, 22);
  const shift = progress(f, 12, 14);
  const reveal = progress(f, 15, 14, (x) => x);
  const glow = interpolate(f, [8, 30], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  return (
    <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center'}}>
      <div
        style={{
          position: 'absolute',
          width: 1100,
          height: 700,
          borderRadius: '50%',
          background: 'radial-gradient(closest-side, rgba(94,234,212,0.12), rgba(167,139,250,0.07) 55%, transparent)',
          opacity: glow,
        }}
      />
      <div style={{display: 'flex', flexDirection: 'column', alignItems: 'center', transform: 'none'}}>
        <Lockup id="end" height={132} parts={parts} shift={shift} reveal={reveal} />
      </div>
    </AbsoluteFill>
  );
};
