import React from 'react';
import {AbsoluteFill, interpolate} from 'remotion';
import {progress} from '../../../shared/anim';
import {assemble, Lockup} from '../../../shared/components/Brand';
import {Reveal} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

/** The lockup builds once more (faster), then the licence line and the URL. */
export const EndCard: React.FC<{url: string; line: string}> = ({url, line}) => {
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
      <div style={{display: 'flex', flexDirection: 'column', alignItems: 'center', transform: 'translateY(-20px)'}}>
        <Lockup id="end" height={132} parts={parts} shift={shift} reveal={reveal} />
        <Reveal at={22} style={{marginTop: 46}}>
          <div style={{font: `500 34px ${FONT.ui}`, color: C.text, letterSpacing: '-0.005em'}}>{line}</div>
        </Reveal>
        <Reveal at={28} style={{marginTop: 26}}>
          <div
            style={{
              font: `500 24px ${FONT.mono}`,
              color: C.accent,
              padding: '10px 22px',
              borderRadius: 999,
              border: `1px solid ${C.accentSoftBorder}`,
              background: 'rgba(20,32,40,0.6)',
            }}
          >
            {url}
          </div>
        </Reveal>
      </div>
    </AbsoluteFill>
  );
};
