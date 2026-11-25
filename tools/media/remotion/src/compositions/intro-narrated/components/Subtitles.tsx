import React from 'react';
import {interpolate, useCurrentFrame, useVideoConfig} from 'remotion';
import {C, FONT} from '../../../shared/theme';

export type Cue = {start: number; end: number; text: string; lines: string[]};

/**
 * Burned-in captions: the cues of the SRT/VTT files (same timings), centred at the bottom on a dark glass pill in the
 * product's tokens; wide enough that most cues fit on one line (the files wrap at 42 characters, the picture does not need
 * to). Each cue fades in and out over 5 frames and rises 8 px.
 */
export const Subtitles: React.FC<{cues: Cue[]}> = ({cues}) => {
  const frame = useCurrentFrame();
  const {fps} = useVideoConfig();
  const t = frame / fps;
  const cue = cues.find((c) => t >= c.start && t < c.end);
  if (!cue) return null;
  const a = cue.start * fps;
  const b = cue.end * fps;
  const p = interpolate(frame, [a, a + 5, b - 5, b], [0, 1, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  return (
    <div style={{position: 'absolute', left: 0, right: 0, bottom: 40, display: 'flex', justifyContent: 'center', pointerEvents: 'none'}}>
      <div
        style={{
          maxWidth: 1640,
          padding: '10px 28px 12px',
          borderRadius: 16,
          background: 'rgba(10,12,16,0.86)',
          border: `1px solid ${C.borderStrong}`,
          boxShadow: '0 20px 50px rgba(0,0,0,0.5)',
          font: `500 36px/1.35 ${FONT.ui}`,
          textWrap: 'balance',
          letterSpacing: '-0.005em',
          color: C.textStrong,
          textAlign: 'center',
          opacity: p,
          transform: `translateY(${(1 - p) * 8}px)`,
        }}
      >
        {cue.text}
      </div>
    </div>
  );
};
