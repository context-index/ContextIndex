import React from 'react';
import {AbsoluteFill, interpolate} from 'remotion';
import {easeInOut, progress} from '../../../shared/anim';
import {assemble, Lockup} from '../../../shared/components/Brand';
import {Reveal} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

export const TAGLINE = 'Your code and docs, understood.';

/** The mark assembles itself (A6), slides into the lockup while the wordmark wipes in, then the tagline. */
export const Opening: React.FC<{tagline?: string}> = ({tagline = TAGLINE}) => {
  const f = useSceneFrame();
  const T = 40;
  const parts = assemble(f - 3, T);
  const shift = progress(f, 34, 20, easeInOut);
  const reveal = progress(f, 38, 20, (x) => x);
  const bloom = interpolate(f, [22, 28, 60], [0, 1, 0.35], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  const scale = interpolate(f, [0, 82], [1.04, 1], {extrapolateRight: 'clamp'});
  return (
    <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center'}}>
      <div
        style={{
          position: 'absolute',
          width: 900,
          height: 900,
          borderRadius: '50%',
          background: 'radial-gradient(circle, rgba(94,234,212,0.16), rgba(167,139,250,0.08) 40%, transparent 68%)',
          opacity: bloom,
          transform: `translateY(-40px) scale(${0.85 + bloom * 0.15})`,
        }}
      />
      <div style={{display: 'flex', flexDirection: 'column', alignItems: 'center', transform: `scale(${scale}) translateY(-30px)`}}>
        <Lockup id="open" height={164} parts={parts} shift={shift} reveal={reveal} />
        <Reveal at={52} style={{marginTop: 42}}>
          <div style={{font: `400 40px ${FONT.ui}`, color: C.text2, letterSpacing: '-0.01em'}}>{tagline}</div>
        </Reveal>
      </div>
    </AbsoluteFill>
  );
};
