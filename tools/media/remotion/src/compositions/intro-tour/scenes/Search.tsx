import React from 'react';
import {useCurrentFrame} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {Caret} from '../components/Motion';
import {Card, ProductWindow, Ring, Stage, useTour} from '../components/Tour';

// Places on the cropped search capture (public/intro-tour/shots/search-page.webp, 1900 px wide).
const TEXT = {left: 205, right: 1070, top: 128, bottom: 202, mid: 165};
const INPUT_BG = 'rgb(245,247,251)';
const PAGE_BG = 'rgb(246,248,250)';
const BUTTON = {left: 1582, top: 113, right: 1777, bottom: 215};
const MODES = {left: 119, top: 249, right: 644, bottom: 330};
const RESULTS = {left: 0, top: 630, right: 1900, bottom: 2260};
const FIRST = {left: 62, top: 974, right: 961, bottom: 1944};
const LINES = {left: 448, top: 1058, right: 575, bottom: 1095};

/**
 * The real query is revealed letter by letter behind the glowing caret (B4), the Search button flashes, the camera pulls out and the
 * results land; a ring marks the search modes (hybrid: keywords and meaning); the filters land and leave; rings mark the top result
 * and its line range.
 */
export const Search: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const rf = useCurrentFrame();
  const typed = progress(f, 8, 30, (x) => x);
  const press = progress(f, 40, 3) * (1 - progress(f, 44, 8));
  const pull = progress(f, 44, 34, easeInOut);
  const results = progress(f, 48, 14);
  const modes = progress(f, 48, 10) * (1 - progress(f, 70, 10));
  const filters = progress(f, 100, 12);
  const first = progress(f, 104, 10);
  const lines = progress(f, 114, 10);
  const scroll = progress(f, 96, 26, easeInOut);
  const cam = {x: mix(40, 0, pull), y: mix(40, 0, pull) + scroll * 520 + drift * 40, zoom: mix(1.55, 1, pull)};
  return (
    <Stage>
      <ProductWindow shot="search-page" url="localhost/search" enter={enter} drift={drift} back={progress(f, 74, 20) * 0.6 * (1 - filters)} cam={cam} from="bottom">
        {/* The captured query, revealed from the left: only the input's own background covers the rest. */}
        <div
          style={{
            position: 'absolute',
            left: mix(TEXT.left, TEXT.right, typed),
            top: TEXT.top,
            width: (TEXT.right - TEXT.left) * (1 - typed) + 4,
            height: TEXT.bottom - TEXT.top,
            background: INPUT_BG,
          }}
        />
        <div style={{position: 'absolute', left: mix(TEXT.left, TEXT.right, typed) - 2, top: TEXT.mid - 24, opacity: 1 - progress(f, 42, 8)}}>
          <Caret frame={rf} height={48} width={5} />
        </div>
        <div
          style={{
            position: 'absolute',
            left: BUTTON.left,
            top: BUTTON.top,
            width: BUTTON.right - BUTTON.left,
            height: BUTTON.bottom - BUTTON.top,
            borderRadius: 26,
            background: `rgba(255,255,255,${0.35 * press})`,
            boxShadow: `0 0 ${70 * press}px rgba(94,234,212,${0.8 * press})`,
          }}
        />
        <div
          style={{
            position: 'absolute',
            left: RESULTS.left,
            top: RESULTS.top,
            width: RESULTS.right - RESULTS.left,
            height: RESULTS.bottom - RESULTS.top,
            background: PAGE_BG,
            opacity: 1 - results,
          }}
        />
        <Ring box={MODES} p={modes} />
        <Ring box={FIRST} p={first} radius={34} />
        <Ring box={LINES} p={lines} radius={14} pad={8} />
      </ProductWindow>
      <Card shot="search-filters" at={74} x={1060} y={330} width={780} tilt={-8} out={filters} />
      <Caption
        index={4}
        kicker="Search"
        lines={['Hybrid search.', {text: 'Keywords + meaning.', accent: true}]}
        sub="Filter by project, kind or path. Every result points to its exact lines."
        start={8}
        width={660}
      />
    </Stage>
  );
};
