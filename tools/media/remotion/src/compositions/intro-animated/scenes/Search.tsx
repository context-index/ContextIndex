import React from 'react';
import {interpolate, useCurrentFrame} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {Caret, IndexLines} from '../components/Motion';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Kicker, ProductWindow, Ring, Stage, VIEW} from '../components/Stage';
import {Shot} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';

const QUERY = 'How does Gin match a route with path parameters?';

// Places on the raw search capture (capture pixels, 2400 px wide).
const INPUT = {left: 692, top: 262, right: 1985, bottom: 346, textX: 708, mid: 305};
const BUTTON = {left: 2082, top: 252, right: 2278, bottom: 356};
const MODES = {left: 620, top: 389, right: 1146, bottom: 471};
const RESULTS = {left: 540, top: 770, right: 1478, bottom: 2600};
const ENTITIES = {left: 1478, top: 770, right: 2400, bottom: 2600};
// The line range of the top result: code/gin.go L90-L135.
const LINES = {left: 954, top: 1203, right: 1069, bottom: 1228};

type Cam = {x: number; y: number; zoom: number};
const lerpCam = (a: Cam, b: Cam, t: number): Cam => ({x: mix(a.x, b.x, t), y: mix(a.y, b.y, t), zoom: mix(a.zoom, b.zoom, t)});

/** The query types into the real search page, the results land, and the camera moves in on the exact lines of the top result. */
export const Search: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const rf = useCurrentFrame();
  const enter = progress(f, 0, 26);
  const drift = progress(f, 0, duration, (x) => x);

  const typed = Math.round(interpolate(f, [6, 34], [0, QUERY.length], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}));
  const press = interpolate(f, [36, 39, 46], [0, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  const modes = progress(f, 38, 12) * (1 - progress(f, 66, 12));
  const pull = progress(f, 44, 34, easeInOut);
  const revealL = progress(f, 48, 14);
  const revealR = progress(f, 54, 14);
  const push = progress(f, 82, 36, easeInOut);
  const lines = progress(f, 96, 14);

  const cam = lerpCam(lerpCam({x: 600, y: 150, zoom: 1.35}, {x: 0, y: 40, zoom: 1}, pull), {x: 520, y: 600, zoom: 1.32}, push);

  return (
    <Stage>
      <ProductWindow url="localhost/search" enter={enter} drift={drift} from="bottom">
        <Shot src="shots/search.webp" w={2400} h={2600} viewW={VIEW.w} viewH={VIEW.h} cam={cam}>
          {/* The query field, typed live over the captured one. */}
          <div
            style={{
              position: 'absolute',
              left: INPUT.left,
              top: INPUT.top,
              width: INPUT.right - INPUT.left,
              height: INPUT.bottom - INPUT.top,
              background: 'rgb(10,13,18)',
            }}
          />
          <div
            style={{
              position: 'absolute',
              left: INPUT.textX,
              top: INPUT.mid - 24,
              height: 48,
              display: 'flex',
              alignItems: 'center',
              font: `400 30px ${FONT.ui}`,
              color: C.textStrong,
              whiteSpace: 'pre',
            }}
          >
            {QUERY.slice(0, typed)}
            <Caret frame={rf} height={40} width={4} opacity={1 - progress(f, 40, 8)} />
          </div>
          <div
            style={{
              position: 'absolute',
              left: BUTTON.left,
              top: BUTTON.top,
              width: BUTTON.right - BUTTON.left,
              height: BUTTON.bottom - BUTTON.top,
              borderRadius: 20,
              background: `rgba(255,255,255,${0.35 * press})`,
              boxShadow: `0 0 ${60 * press}px rgba(94,234,212,${0.7 * press})`,
            }}
          />
          {/* Results and related entities land after the search. */}
          <div style={{position: 'absolute', left: RESULTS.left, top: RESULTS.top, width: RESULTS.right - RESULTS.left, height: RESULTS.bottom - RESULTS.top, background: 'rgb(10,12,16)', opacity: 1 - revealL}} />
          <div style={{position: 'absolute', left: ENTITIES.left, top: ENTITIES.top, width: ENTITIES.right - ENTITIES.left, height: ENTITIES.bottom - ENTITIES.top, background: 'rgb(10,12,16)', opacity: 1 - revealR}} />
          {f < 48 ? (
            <div style={{position: 'absolute', left: RESULTS.left + 30, top: RESULTS.top + 60, display: 'flex', gap: 20, alignItems: 'center', opacity: progress(f, 38, 4)}}>
              <IndexLines frame={rf} width={60} />
            </div>
          ) : null}
          <Ring box={MODES} p={modes} radius={24} />
          <Ring box={LINES} p={lines} radius={16} pad={12} width={4} />
        </Shot>
      </ProductWindow>
      <Kicker index={3} label="Search" />
    </Stage>
  );
};
