import React from 'react';
import {AbsoluteFill} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {assemble, Lockup} from '../../../shared/components/Brand';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

/** The request in Gin's Quick Start opens the film. Its return value closes it. */
export const Bookend: React.FC<{closing?: boolean}> = ({closing = false}) => {
  const frame = useSceneFrame();
  const draw = closing ? 22 : 38;
  const shift = progress(frame, draw * 0.65, draw * 0.55, easeInOut);
  const example = progress(frame, draw * 1.15, 16);
  const result = progress(frame, draw * 1.65, 12);
  return (
    <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center'}}>
      <div style={{display: 'grid', justifyItems: 'center', gap: 44, transform: 'translateY(-18px)'}}>
        <Lockup id={closing ? 'v5-signature' : 'v5-opening'} height={148} parts={assemble(frame, draw)}
          shift={shift} reveal={progress(frame, draw * 0.8, draw * 0.6)} />
        <div style={{display: 'flex', alignItems: 'baseline', gap: 24, opacity: example,
          transform: `translateY(${mix(14, 0, example)}px)`, font: `500 36px ${FONT.mono}`}}>
          {closing ? <>
            <span style={{color: C.text}}>c.Param("name")</span>
            <span style={{color: C.muted, opacity: result}}>→</span>
            <span style={{color: C.accent, opacity: result}}>"john"</span>
          </> : <>
            <span style={{color: C.muted}}>GET</span>
            <span style={{color: C.text}}>/user/<span style={{color: C.accent}}>john</span></span>
          </>}
        </div>
      </div>
    </AbsoluteFill>
  );
};
