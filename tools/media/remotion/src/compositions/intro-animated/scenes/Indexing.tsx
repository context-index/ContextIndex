import React from 'react';
import {interpolate} from 'remotion';
import {easeInOut, easeOut, mix, progress} from '../../../shared/anim';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Kicker, ProductWindow, Ring, Stage, VIEW} from '../components/Stage';
import {Shot} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';

// Places on the raw Indexing Jobs capture (capture pixels). The capture shows a full rebuild of openiddict-core at 368 / 415 files
// (89 %); the scene runs the same progress up to that state: bar, file count and percentages are redrawn over the capture.
const TOTAL = 415;
const DONE = 368;
const BAR = {left: 866, top: 502, width: 720, height: 10};
const SURFACE = 'rgb(15,18,24)';
const CARD = {left: 562, top: 374, right: 2336, bottom: 766};

/** The Indexing Jobs page: the camera moves in on "Indexing now" while the running rebuild counts its files. */
export const Indexing: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const enter = progress(f, 0, 28);
  const drift = progress(f, 0, duration, (x) => x);
  const push = progress(f, 8, 52, easeInOut);
  const run = interpolate(f, [14, 96], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: easeOut});
  const files = Math.round(mix(214, DONE, run));
  const pct = Math.round((files / TOTAL) * 100);
  const ring = progress(f, 40, 14) * (1 - progress(f, 92, 14));
  const cam = {x: mix(0, 505, push), y: mix(0, 290, push), zoom: mix(1, 1.28, push)};
  return (
    <Stage>
      <ProductWindow url="localhost/indexing" enter={enter} drift={drift} from="left">
        <Shot src="shots/indexing.webp" w={2400} h={1900} viewW={VIEW.w} viewH={VIEW.h} cam={cam}>
          {/* The progress bar */}
          <div style={{position: 'absolute', left: BAR.left - 2, top: BAR.top - 2, width: BAR.width + 4, height: BAR.height + 4, background: SURFACE}} />
          <div style={{position: 'absolute', left: BAR.left, top: BAR.top, width: BAR.width, height: BAR.height, borderRadius: 5, background: C.track, overflow: 'hidden'}}>
            <div style={{width: (BAR.width * pct) / 100, height: '100%', borderRadius: 5, background: C.accent}} />
          </div>
          {/* The counters, redrawn in the product's fonts at the capture's size and baseline. */}
          <svg width={2400} height={900} style={{position: 'absolute', left: 0, top: 0, overflow: 'visible'}}>
            <rect x={1604} y={488} width={520} height={38} fill={SURFACE} />
            <rect x={1082} y={598} width={192} height={42} fill={SURFACE} />
            <rect x={1990} y={598} width={74} height={34} fill={SURFACE} />
            <text x={1611} y={513.5} fill={C.muted} style={{font: `400 24px ${FONT.ui}`}}>
              {`Runs: 1 · ${pct} % done · time left not known yet`}
            </text>
            <text x={1087} y={628.5} fill={C.text2} style={{font: `400 26px ${FONT.ui}`}}>
              {`${files} / ${TOTAL} files`}
            </text>
            <text x={2057} y={625.5} textAnchor="end" fill={C.muted} style={{font: `400 25px ${FONT.mono}`}}>
              {`${pct} %`}
            </text>
          </svg>
          <Ring box={CARD} p={ring} radius={34} />
        </Shot>
      </ProductWindow>
      <Kicker index={2} label="Indexing" />
    </Stage>
  );
};
