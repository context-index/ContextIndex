import React from 'react';
import {AbsoluteFill, interpolate} from 'remotion';
import {progress} from '../../../shared/anim';
import {assemble, Lockup} from '../../../shared/components/Brand';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

/** v2's end card: the lockup builds once more (faster), then the licence line. No address: the site is not public yet. */
export const EndCard: React.FC<{line?: string}> = ({line = 'Source-available · Self-hosted'}) => {
  const f = useSceneFrame();
  const parts = assemble(f, 22);
  const shift = progress(f, 12, 14);
  const reveal = progress(f, 15, 14, (x) => x);
  const text = progress(f, 18, 14);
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
      <div style={{display: 'flex', flexDirection: 'column', alignItems: 'center', transform: 'translateY(-20px)'}}>
        <Lockup id="tour-end" height={132} parts={parts} shift={shift} reveal={reveal} />
        {/* A plain ease instead of the caption spring: the line must be fully there while the closing words are spoken. */}
        <div style={{marginTop: 46, opacity: text, transform: `translateY(${(1 - text) * 24}px)`, filter: text < 0.99 ? `blur(${(1 - text) * 8}px)` : undefined}}>
          <div style={{font: `500 34px ${FONT.ui}`, color: C.text, letterSpacing: '-0.005em'}}>{line}</div>
        </div>
      </div>
    </AbsoluteFill>
  );
};
