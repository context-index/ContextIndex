import React from 'react';
import {AbsoluteFill, interpolate, useCurrentFrame} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {Caret, Constellation, CONSTELLATION_NODES, IndexLines, nodesLit} from '../components/Motion';
import {Shot, TITLE_BAR, Window} from '../../../shared/components/Window';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

const QUERY = 'How does Gin match a route with path parameters?';

// Places on the raw search capture (capture pixels, 2400 px wide).
const INPUT = {left: 690, top: 258, right: 1975, bottom: 350, textX: 711, mid: 304};
const BUTTON = {left: 2082, top: 252, right: 2280, bottom: 356};
const RESULTS = {left: 540, top: 790, right: 1478, bottom: 2160};
const ENTITIES = {left: 1478, top: 760, right: 2400, bottom: 2160};
const RESULT_CARD = {left: 561, top: 1114, right: 1462, bottom: 2084};
const ENTITY_CARD = {left: 1497, top: 795, right: 2334, bottom: 2142};

const Ring: React.FC<{box: typeof RESULT_CARD; p: number}> = ({box, p}) => (
  <div
    style={{
      position: 'absolute',
      left: box.left - 10,
      top: box.top - 10,
      width: box.right - box.left + 20,
      height: box.bottom - box.top + 20,
      borderRadius: 30,
      border: `5px solid ${C.accent}`,
      boxShadow: `0 0 60px rgba(94,234,212,${0.45 * p}), inset 0 0 40px rgba(94,234,212,${0.12 * p})`,
      opacity: p,
      transform: `scale(${1.03 - 0.03 * p})`,
    }}
  />
);

/** The query types into the real search page, results land, the related entities grow into a constellation (B3). */
export const Search: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const rf = useCurrentFrame();
  const enter = progress(f, 0, 26);
  const drift = progress(f, 0, duration, (x) => x);

  const typed = Math.round(interpolate(f, [8, 38], [0, QUERY.length], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}));
  const press = interpolate(f, [40, 43, 50], [0, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  const pull = progress(f, 44, 34, easeInOut);
  const revealL = progress(f, 46, 14);
  const revealR = progress(f, 52, 14);
  const ringL = progress(f, 52, 12);
  const ringR = progress(f, 58, 12);
  const card = progress(f, 64, 20);
  const seconds = Math.max(0, (f - 68) / 30) * 1.2;

  const W = 1060;
  const H = 800;
  const cam = {
    x: mix(560, 0, pull),
    y: mix(150, 40, pull) + drift * 60,
    zoom: mix(1.33, 1, pull),
  };

  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Window
        width={W}
        height={H}
        url="localhost/search"
        glow={enter}
        style={{
          left: 770,
          top: 140,
          opacity: enter,
          transform: `translateY(${(1 - enter) * 140}px) rotateY(${mix(-16, -9, enter) + drift * 3}deg) rotateX(${mix(10, 3, enter)}deg)`,
          transformOrigin: '0% 50%',
        }}
      >
        <Shot src="shots/search.webp" w={2400} h={2160} viewW={W} viewH={H - TITLE_BAR} cam={cam}>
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
            <Caret frame={rf} height={40} width={4} opacity={1 - progress(f, 44, 8)} />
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
          {f < 46 ? (
            <div style={{position: 'absolute', left: RESULTS.left + 30, top: RESULTS.top + 60, display: 'flex', gap: 20, alignItems: 'center', opacity: progress(f, 40, 4)}}>
              <IndexLines frame={rf} width={60} />
            </div>
          ) : null}
          <Ring box={RESULT_CARD} p={ringL * (1 - card)} />
          <Ring box={ENTITY_CARD} p={ringR * (1 - 0.5 * card)} />
        </Shot>
      </Window>

      <div
        style={{
          position: 'absolute',
          left: 1050,
          top: 640,
          width: 800,
          padding: '24px 30px 20px',
          borderRadius: 22,
          background: C.surface,
          border: `1px solid ${C.borderStrong}`,
          boxShadow: '0 40px 100px rgba(0,0,0,0.7), 0 0 0 1px rgba(94,234,212,0.08)',
          opacity: card,
          transform: `translateY(${(1 - card) * 50}px) scale(${0.96 + 0.04 * card})`,
          filter: card < 1 ? `blur(${(1 - card) * 8}px)` : undefined,
        }}
      >
        <div style={{display: 'flex', alignItems: 'center', gap: 12, marginBottom: 6}}>
          <span style={{font: `600 15px ${FONT.mono}`, letterSpacing: '0.14em', color: C.accent, textTransform: 'uppercase'}}>Knowledge graph</span>
          <span style={{font: `400 17px ${FONT.ui}`, color: C.muted}}>
            Connecting related entities · {Math.min(CONSTELLATION_NODES, nodesLit(seconds))} of {CONSTELLATION_NODES}
          </span>
        </div>
        <Constellation seconds={seconds} width={740} />
      </div>

      <Caption
        index={2}
        kicker="Search"
        lines={['Hybrid search', {text: '+ knowledge graph.', accent: true}]}
        sub="Keywords, meaning and relationships in one query, across every project."
        start={8}
        width={660}
      />
    </AbsoluteFill>
  );
};
