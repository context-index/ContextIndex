import React from 'react';
import {AbsoluteFill, interpolate, useCurrentFrame} from 'remotion';
import {easeCard, easeInOut, mix, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Window} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';
import {Caret, Shimmer} from '../../intro-tour/components/Motion';
import {GinCapture, type CaptureBox} from './GinCapture';

// DocsWorkspace.GinQuestion. The edited answer preserves the example and the actual P2/P3 passage IDs from chat/answer.
// P3 is docs/doc.md:134–168 (path parameters); P2 is docs/doc.md:170–215 (query strings). Gin 73726dc606.
const INLINE: React.CSSProperties = {fontFamily: FONT.mono, fontSize: '0.89em', background: '#151a23', padding: '1px 8px', borderRadius: 9};
const CITE: React.CSSProperties = {
  font: `650 22px ${FONT.ui}`, color: C.accent, background: C.accentSoft, border: `2px solid ${C.accentSoftBorder}`,
  borderRadius: 18, padding: '3px 10px', verticalAlign: '3px',
};
type Fragment = readonly [text: string, style?: React.CSSProperties];
const firstLine: Fragment[] = [['A request to '], ['/user/john', INLINE], [' matches '], ['/user/:name', INLINE], ['.']];
const secondLine: Fragment[] = [['The handler reads the captured name with '], ['c.Param("name")', INLINE], ['. '], ['P3', CITE]];
const lastLine: Fragment[] = [['Use '], ['c.Query', INLINE], [' for values in the query string. '], ['P2', CITE]];
const stringColor = {color: '#95d9a9'};
const symbolColor = {color: '#84b9f7'};
const functionColor = {color: '#c4b2ff'};
const goLines: Fragment[][] = [
  [['router.GET('], ['"/user/:name"', stringColor], [', '], ['func', functionColor], ['(c *gin.'], ['Context', symbolColor], [') {']],
  [['  name := c.'], ['Param', symbolColor], ['('], ['"name"', stringColor], [')']],
  [['  c.'], ['String', symbolColor], ['(http.'], ['StatusOK', symbolColor], [', '], ['"Hello %s"', stringColor], [', name)']],
  [['})']],
];
const goBeats = [0.303, 0.391, 0.451, 0.522, 0.535];
const WIDTH = 1136;
const PAGE_WIDTH = 1326;

/** Keep the real Markdown line breaks and let seeking to any frame reconstruct the exact prefix. */
const StreamLine: React.FC<{parts: Fragment[]; reveal: number; frame: number; code?: boolean}> = ({parts, reveal, frame, code}) => {
  let remaining = Math.floor(reveal * parts.reduce((n, [text]) => n + text.length, 0));
  return (
    <div style={{
      whiteSpace: 'pre', height: code ? 42 : 48, color: C.text,
      font: code ? `450 27px/42px ${FONT.mono}` : `400 30px/48px ${FONT.ui}`,
    }}>
      {parts.map(([text, style], index) => {
        const count = Math.min(remaining, text.length);
        remaining -= count;
        return count && (style !== CITE || count === text.length) ? <span key={index} style={style}>{text.slice(0, count)}</span> : null;
      })}
      {reveal > 0 && reveal < 1 && <Caret frame={frame} height={code ? 28 : 32} width={3} />}
    </div>
  );
};

// A magnified detail from the selected ChatSources evidence item (SourceRef + CodeBlock + OpenAtLine).
// The excerpt is framed at its matching lines, copied from docs/doc.md in the pinned showcase repository.
const Passage: React.FC<{amount: number}> = ({amount}) => (
  <div style={{
    position: 'absolute', left: 110, top: 695, width: 548, padding: '20px 20px 17px', boxSizing: 'border-box',
    background: '#101c20', border: `1px solid ${C.accentSoftBorder}`, borderRadius: 15,
    boxShadow: '0 22px 60px rgba(0,0,0,0.44)', opacity: amount, transform: `translateY(${(1 - amount) * 34}px)`,
  }}>
    <div style={{display: 'flex', alignItems: 'center', gap: 11, color: C.textStrong, font: `600 21px ${FONT.ui}`}}>
      <span style={{...CITE, fontSize: 17, padding: '2px 8px', borderRadius: 7}}>P3</span> Gin
    </div>
    <div style={{margin: '8px 0 12px', color: C.text2, font: `500 18px ${FONT.mono}`}}>
      gin · code/docs/doc.md <span style={{color: C.accent}}>L134–L168</span>
    </div>
    <div data-testid="chat-evidence-text" style={{
      border: `1px solid ${C.borderStrong}`, borderRadius: 9, background: C.inset,
      padding: '10px 9px', color: C.text, font: `400 15px/1.55 ${FONT.mono}`,
    }}>
      {goLines.map((parts, i) => (
        <div key={i} style={{display: 'flex', whiteSpace: 'pre'}}>
          <span style={{color: C.muted, width: 38, flex: 'none'}}>{139 + i}</span>{parts.map(([s]) => s).join('')}
        </div>
      ))}
    </div>
    <div style={{marginTop: 10, display: 'inline-block', border: `1px solid ${C.borderStrong}`, borderRadius: 6, padding: '5px 11px', color: C.text2, font: `500 16px ${FONT.ui}`}}>
      <span style={{fontFamily: FONT.mono}}>‹›</span> Open at line 134
    </div>
  </div>
);

export const Chat: React.FC<{duration: number}> = ({duration}) => {
  const t = useSceneFrame() / duration;
  const frame = useCurrentFrame();
  const enter = progress(t, 0.012, 0.1);
  const finish = progress(t, 0.644, 0.045);
  const expand = progress(t, 0.694, 0.1, easeInOut);
  const select = progress(t, 0.806, 0.038);
  const detail = progress(t, 0.836, 0.069, easeCard);
  const scroll = 151 * progress(t, 0.285, 0.217, easeInOut) + 201 * progress(t, 0.581, 0.19, easeInOut);
  const stream = (start: number, end: number) => progress(t, start, end - start, x => x);
  const edge = interpolate(t, [0.142, 0.209, 0.285, ...goBeats, 0.552, 0.644], [8, 52, 60, 172, 209, 251, 293, 307, 367, 378], {
    extrapolateLeft: 'clamp', extrapolateRight: 'clamp',
  });

  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Window width={WIDTH} height={815} url="localhost/chat" glow={0.4 * enter} style={{
        left: 694, top: 131, opacity: enter, transformOrigin: '20% 50%',
        transform: `translateY(${(1 - enter) * 37}px) rotateY(${mix(-9, -3.5, expand)}deg) rotateX(1.8deg)`,
      }}>
        {/* The clip ends before the original assistant message. No finished response exists behind the stream. */}
        <div style={{width: PAGE_WIDTH, height: 900, transformOrigin: '0 0', transform: `scale(${WIDTH / PAGE_WIDTH})`, background: '#0e1218'}}>
          <GinCapture shot="chat-page" box={[550, 24, PAGE_WIDTH, 134]} style={{left: 0, top: 0}} />
          <div style={{position: 'absolute', top: 134, width: PAGE_WIDTH, height: 766, overflow: 'hidden'}}>
            <div style={{position: 'absolute', width: '100%', transform: `translateY(${-scroll}px)`}}>
              <GinCapture shot="chat-page" box={[550, 174, PAGE_WIDTH, 259]} style={{left: 0, top: 0}} />
              <GinCapture shot="chat-answer" box={[0, 0, 628, 62]} style={{left: 49, top: 273}} />
              <div style={{position: 'absolute', top: 354, left: 134, width: 1144}}>
                {t < 0.142 && <div style={{position: 'absolute', top: 0, left: 0}}><Shimmer frame={frame} text="Thinking" size={29} /></div>}
                <div data-testid="chat-answer-body">
                  <StreamLine parts={firstLine} reveal={stream(0.142, 0.209)} frame={frame} />
                  <StreamLine parts={secondLine} reveal={stream(0.209, 0.286)} frame={frame} />
                  <div style={{
                    position: 'relative', margin: '13px 0 14px', height: 234, boxSizing: 'border-box', overflow: 'hidden',
                    borderRadius: 17, border: `2px solid ${C.border}`, background: 'rgb(10,13,19)', opacity: progress(t, 0.285, 0.03),
                  }}>
                    <GinCapture shot="chat-answer" box={[86, 418, 1140, 50]} style={{top: 0, left: 0, borderBottom: `1px solid ${C.border}`}} />
                    <div style={{position: 'absolute', top: 53, left: 26}}>
                      {goLines.map((parts, i) => <StreamLine key={i} code parts={parts} frame={frame} reveal={stream(goBeats[i], goBeats[i + 1])} />)}
                    </div>
                  </div>
                  <StreamLine parts={lastLine} reveal={stream(0.552, 0.644)} frame={frame} />
                  <div style={{
                    position: 'absolute', top: edge, left: -17, height: 31, width: 3, borderRadius: 5,
                    background: C.accent, boxShadow: '0 0 15px rgba(94,234,212,0.55)',
                    opacity: 0.8 * progress(t, 0.14, 0.025) * (1 - finish),
                  }} />
                </div>
                <div style={{position: 'relative', marginTop: 12, height: 555, opacity: finish}}>
                  <GinCapture shot="chat-sources" box={[20, 0, 182, 53]} style={{left: 0, top: 0}} />
                  <div style={{position: 'absolute', top: 59, left: -3, width: 1150, height: 465 * expand, overflow: 'hidden'}}>
                    {Array.from({length: 8}, (_, i) => {
                      const row = Math.floor(i / 2);
                      const column = i % 2;
                      const box: CaptureBox = [column === 0 ? 24 : 602, 64 + row * 112, 566, 103];
                      const fly = progress(t, 0.699 + row * 0.022 + column * 0.012, 0.061, easeCard);
                      return <GinCapture key={i} shot="chat-sources" box={box} style={{
                        left: 3 + column * 577, top: 5 + 112 * row, opacity: fly, transform: `translateY(${(1 - fly) * 35}px)`,
                        outline: i === 2 ? `3px solid rgba(94,234,212,${select * 0.85})` : undefined, borderRadius: 19,
                      }} />;
                    })}
                  </div>
                  <div style={{position: 'absolute', left: 0, top: 59 + 465 * expand, width: 875, height: 64}}>
                    <GinCapture shot="chat-sources" box={[20, 574, 870, 62]} style={{left: 0, top: 0}} />
                    <div style={{
                      position: 'absolute', left: 201, top: 22, width: 46, height: 30, display: 'grid', placeItems: 'center',
                      background: '#0e1218', color: C.text2,
                    }}>
                      <svg width="20" height="14" viewBox="0 0 20 14" fill="none" style={{transform: `rotate(${expand * 180}deg)`}}>
                        <path d="m3 4 7 7 7-7" stroke="currentColor" strokeWidth="2.5" />
                      </svg>
                    </div>
                  </div>
                </div>
              </div>
            </div>
          </div>
        </div>
      </Window>
      <Caption index={4} kicker="AI chat" lines={['Read the answer.', {text: 'Follow the source.', accent: true}]}
        sub="Inspect the passage behind a citation." width={555} size={62} top={-148} />
      <Passage amount={detail} />
    </AbsoluteFill>
  );
};
