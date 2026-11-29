import React from 'react';
import {AbsoluteFill, useCurrentFrame} from 'remotion';
import {easeCard, easeInOut, mix, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Window} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';
import {Caret, IndexLines} from '../../intro-tour/components/Motion';
import {GinCapture, type CaptureBox} from './GinCapture';

// DocsWorkspace.SearchShotsAsync and the two visible SearchResultCards in search/page at Gin 73726dc606.
const QUERY = 'How does Gin match a route with path parameters?';
const RESULTS: CaptureBox[] = [[56, 968, 913, 982], [56, 1958, 913, 302]];
const FIELD = {position: 'absolute', left: 118, top: 112, width: 1444, height: 104, boxSizing: 'border-box', borderRadius: 24} as const;
const SEARCH_BUTTON = {position: 'absolute', left: 1582, top: 112, width: 196, height: 104, borderRadius: 24} as const;
const WIDTH = 1150;

const EmptyResults: React.FC = () => (
  <div style={{
    position: 'absolute', left: 60, top: 653, width: 1776, height: 340, boxSizing: 'border-box',
    border: `2px dashed ${C.borderStrong}`, borderRadius: 24, background: C.inset, textAlign: 'center',
    display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', gap: 10, color: C.text2,
  }}>
    <div style={{width: 84, height: 84, display: 'grid', placeItems: 'center', borderRadius: 24, background: C.surface2, border: `2px solid ${C.border}`}}>
      <svg width="40" height="40" viewBox="0 0 24 24" fill="none" stroke={C.accent} strokeWidth="1.8" strokeLinecap="round">
        <circle cx="10.5" cy="10.5" r="6.8" /><path d="m16 16 5 5" />
      </svg>
    </div>
    <div style={{font: `600 32px ${FONT.ui}`, color: C.textStrong}}>What are you looking for?</div>
    <div style={{font: `400 28px/1.45 ${FONT.ui}`, maxWidth: 1100}}>
      Search documentation and code in any language. Use filters to narrow by project, kind, branch or path.
    </div>
    <div style={{font: `400 24px ${FONT.ui}`}}><kbd>/</kbd> focuses the search field</div>
  </div>
);

export const Search: React.FC<{duration: number}> = ({duration}) => {
  const t = useSceneFrame() / duration;
  const frame = useCurrentFrame();
  const entrance = progress(t, 0.015, 0.105);
  const focus = progress(t, 0.075, 0.035) * (1 - progress(t, 0.406, 0.04));
  const count = Math.floor(QUERY.length * progress(t, 0.115, 0.232, x => x));
  const aim = progress(t, 0.331, 0.072, easeInOut);
  const press = progress(t, 0.397, 0.012) * (1 - progress(t, 0.415, 0.035));
  const searching = t >= 0.414 && t < 0.476;
  const pull = progress(t, 0.419, 0.161, easeInOut);
  const results = progress(t, 0.476, 0.055);
  const next = progress(t, 0.62, 0.184, easeInOut);
  const findLines = progress(t, 0.812, 0.072);
  const zoom = mix(1.28, 1.0, pull) + 0.085 * next;
  const scale = WIDTH / 1900 * zoom;
  const cameraX = mix(mix(84, 324, aim), 22, pull);
  const cameraY = 40 + 479 * pull + 611 * next;

  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Window width={WIDTH} height={783} url="localhost/search" glow={0.5 * entrance} style={{
        left: 683, top: 147, opacity: entrance, transformOrigin: '15% 50%',
        transform: `translateY(${(1 - entrance) * 54}px) rotateY(${mix(-12, -4, pull)}deg) rotateX(${mix(3, 1.3, pull)}deg)`,
      }}>
        <div style={{position: 'absolute', inset: 0, background: C.bg, overflow: 'hidden'}}>
          <div style={{
            position: 'absolute', left: 0, top: 0, width: 1900, height: 2260, background: C.bg, transformOrigin: '0 0',
            transform: `scale(${scale}) translate(${-cameraX}px, ${-cameraY}px)`,
          }}>
            {/* Only the original search form is mounted. Its input text is replaced from edge to edge. */}
            <GinCapture shot="search-page" box={[0, 0, 1900, 618]} style={{left: 0, top: 0}} />
            <div style={{...FIELD, border: `3px solid rgba(94,234,212,${focus})`, boxShadow: `0 0 0 6px rgba(94,234,212,${0.18 * focus})`}} />
            <div style={{
              position: 'absolute', left: 202, top: 127, width: 1250, height: 75, paddingLeft: 6, display: 'flex',
              alignItems: 'center', font: `400 31px ${FONT.ui}`, color: C.textStrong, background: 'rgb(10,13,19)', whiteSpace: 'pre',
            }}>
              {count === 0 && <span style={{position: 'absolute', left: 6, color: C.muted}}>e.g. how is an order cancelled?</span>}
              {QUERY.slice(0, count)}
              <Caret frame={frame} height={38} width={3} opacity={focus} />
            </div>
            {(count === 0 || searching) && <div style={{...SEARCH_BUTTON, background: 'rgba(10,12,16,0.54)'}} />}
            <div style={{...SEARCH_BUTTON, background: `rgba(255,255,255,${press * 0.34})`, boxShadow: `0 0 0 ${press * 8}px rgba(94,234,212,${press * 0.42})`}} />

            {t < 0.414 && <EmptyResults />}
            {searching && <div style={{
              position: 'absolute', top: 654, left: 60, width: 1776, height: 188, borderRadius: 24, background: C.surface,
              border: `2px solid ${C.border}`, display: 'grid', placeItems: 'center',
            }}><IndexLines frame={frame} width={70} /></div>}
            <GinCapture shot="search-page" box={[55, 648, 915, 302]} style={{left: 55, top: 648, opacity: results}} />
            <GinCapture shot="search-page" box={[991, 648, 855, 1612]} style={{left: 991, top: 648, opacity: results}} />
            {RESULTS.map((box, i) => {
              const arrive = progress(t, i === 0 ? 0.51 : 0.705, 0.075, easeCard);
              return <GinCapture key={box[1]} shot="search-page" box={box} style={{
                left: box[0], top: box[1], opacity: arrive, transform: `translateY(${(1 - arrive) * 38}px)`,
              }} />;
            })}
            <div style={{
              position: 'absolute', left: 508, top: 2092, width: 180, height: 47, borderRadius: 12, opacity: findLines,
              border: `3px solid ${C.accent}`, boxShadow: '0 0 22px rgba(94,234,212,0.24)',
            }} />
          </div>
        </div>
      </Window>
      <Caption index={2} kicker="Hybrid search" lines={['Find the route.', {text: 'Read the lines.', accent: true}]}
        sub="The search finds Gin’s router and its worked example." width={553} size={66} />
    </AbsoluteFill>
  );
};
