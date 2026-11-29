import React from 'react';
import {AbsoluteFill} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {assemble, Lockup} from '../../../shared/components/Brand';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

export const Bookend: React.FC<{closing?: boolean}> = ({closing = false}) => {
  const frame = useSceneFrame();
  const draw = closing ? 22 : 38;
  const shift = progress(frame, draw * 0.65, draw * 0.55, easeInOut);
  const headline = progress(frame, draw * 1.15, 16);
  const secondLine = progress(frame, draw * 1.65, 14);
  return (
    <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center'}}>
      <div style={{display: 'grid', justifyItems: 'center', gap: 44, transform: 'translateY(-18px)'}}>
        <Lockup id={closing ? 'v5-signature' : 'v5-opening'} height={148} parts={assemble(frame, draw)}
          shift={shift} reveal={progress(frame, draw * 0.8, draw * 0.6)} />
        <div style={{textAlign: 'center', opacity: headline, transform: `translateY(${mix(16, 0, headline)}px)`,
          font: `550 56px/1.16 ${FONT.display}`, letterSpacing: '-0.035em'}}>
          <div style={{color: C.textStrong}}>{closing ? 'Connect through MCP.' : 'Your code, indexed.'}</div>
          <div style={{color: C.accent, opacity: secondLine, transform: `translateY(${mix(12, 0, secondLine)}px)`}}>
            {closing ? 'Follow the cited lines.' : 'In your assistant via MCP.'}
          </div>
        </div>
      </div>
    </AbsoluteFill>
  );
};
