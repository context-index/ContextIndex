import React from 'react';
import {useCurrentFrame} from 'remotion';
import {easeCard, progress} from '../../../shared/anim';
import {Mark} from '../../../shared/components/Brand';
import {Caret, IndexLines, Shimmer, tokenStyle} from '../components/Motion';
import {Shot} from '../../../shared/components/Window';
import {FrontCard, Kicker, ProductWindow, Stage, VIEW} from '../components/Stage';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

// The question, the model, the sources (file and line range), the answer's opening and the footer figures are those of the real
// conversation on the current documentation captures (chat/answer: Gin, a public example project, IBM Granite 3.3 2B on the GPU).
// The answer is the real answer's first sentence and the start of its first point (the real one has 7 points and 8 sources).
const QUESTION = 'How does Gin match a request path to a route with path parameters? Cite the files.';
const SOURCES = [
  {kind: 'P1', name: 'gin.go', meta: 'L 137–189'},
  {kind: 'P2', name: 'doc.md', meta: 'L 170–215'},
  {kind: 'P3', name: 'doc.md', meta: 'L 134–168'},
  {kind: 'P4', name: 'routergroup.go', meta: 'L 201–214'},
];
// Text between backticks is set in the mono font, like inline code in the chat.
const ANSWER =
  "Gin matches a request path to a route with path parameters using a combination of parsing the URL and utilizing the defined routes in its routing system. Gin's `addRoute` function (source `P6`) is responsible for registering routes.";

type Tok = {text: string; code: boolean};
const TOKENS: Tok[] = ANSWER.split(/(`[^`]+`)/)
  .filter(Boolean)
  .flatMap((part): Tok[] =>
    part.startsWith('`')
      ? [{text: part.slice(1, -1), code: true}]
      : part
          .split(/(\s+)/)
          .filter(Boolean)
          .map((t) => ({text: t, code: false})),
  );
const WORDS = TOKENS.filter((t) => t.text.trim() !== '').length;

// Phases, in frames from the start of the scene.
const T_THINK = 18;
const T_SEARCH = 36;
const T_STREAM = 62;
const T_DONE = 126;

const SourceCard: React.FC<{s: (typeof SOURCES)[number]; at: number; f: number}> = ({s, at, f}) => {
  const p = progress(f, at, 12, easeCard);
  const md = s.name.endsWith('.md');
  return (
    <div
      style={{
        display: 'flex',
        alignItems: 'center',
        gap: 12,
        padding: '10px 16px 10px 11px',
        borderRadius: 14,
        background: C.inset,
        border: `1px solid ${C.border}`,
        opacity: p,
        transform: `translateY(${(1 - p) * 16}px) scale(${0.96 + 0.04 * p})`,
      }}
    >
      <span
        style={{
          display: 'grid',
          placeItems: 'center',
          width: 32,
          height: 32,
          borderRadius: 8,
          font: `700 12px ${FONT.ui}`,
          color: md ? C.accent2Text : C.accent,
          background: md ? C.accent2Soft : C.accentSoft,
          border: `1px solid ${md ? C.accent2Border : C.accentSoftBorder}`,
        }}
      >
        {s.kind}
      </span>
      <span style={{font: `500 20px ${FONT.mono}`, color: C.textStrong}}>{s.name}</span>
      <span style={{font: `400 17px ${FONT.ui}`, color: C.muted}}>{s.meta}</span>
    </div>
  );
};

/** A question, B1 "Thinking", B2 sources fly in, B4 the answer streams with the glowing caret. */
export const Chat: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const rf = useCurrentFrame();
  const enter = progress(f, 0, 26);
  const card = progress(f, 10, 24);
  const drift = progress(f, 0, duration, (x) => x);

  const think = progress(f, T_THINK, 6) * (1 - progress(f, T_SEARCH - 4, 6));
  const search = progress(f, T_SEARCH - 2, 8);
  const found = progress(f, T_STREAM - 6, 6);
  const streaming = f >= T_STREAM;
  const perWord = (T_DONE - T_STREAM) / WORDS;
  const caretOut = progress(f, T_DONE + 2, 8);
  const footer = progress(f, T_DONE + 2, 10);

  let w = 0;
  const tokens = TOKENS.map((t, i) => {
    if (t.text.trim() === '') return <span key={i}>{t.text}</span>;
    const at = T_STREAM + w * perWord;
    w++;
    if (f < at) return null;
    return t.code ? (
      <code
        key={i}
        style={{
          ...tokenStyle(f, at),
          font: `500 22px ${FONT.mono}`,
          color: C.textStrong,
          background: C.surface3,
          border: `1px solid ${C.borderStrong}`,
          borderRadius: 7,
          padding: '1px 7px',
        }}
      >
        {t.text}
      </code>
    ) : (
      <span key={i} style={tokenStyle(f, at)}>
        {t.text}
      </span>
    );
  });

  return (
    <Stage>
      <ProductWindow url="localhost/chat" enter={enter} drift={drift} back={card} from="right">
        <Shot src="shots/chat.webp" w={2400} h={1800} viewW={VIEW.w} viewH={VIEW.h} cam={{x: 40 + drift * 60, y: 20 + drift * 40, zoom: 1.06}} />
      </ProductWindow>

      <FrontCard p={card} drift={drift} style={{left: 450, top: 196, width: 1020, padding: '34px 40px 30px', borderRadius: 26}}>
        {/* The question */}
        <div style={{display: 'flex', justifyContent: 'flex-end', marginBottom: 26}}>
          <div
            style={{
              maxWidth: 720,
              padding: '16px 22px',
              borderRadius: 20,
              borderTopRightRadius: 6,
              background: C.surface3,
              border: `1px solid ${C.border}`,
              font: `400 25px/1.45 ${FONT.ui}`,
              color: C.textStrong,
            }}
          >
            {QUESTION}
          </div>
        </div>

        {/* The answer */}
        <div style={{display: 'flex', gap: 18}}>
          <div
            style={{
              flex: 'none',
              width: 52,
              height: 52,
              borderRadius: 14,
              background: C.surface2,
              border: `1px solid ${C.border}`,
              display: 'grid',
              placeItems: 'center',
            }}
          >
            {/* The assistant mark; its sparkle pulses while the assistant works (1.6 s, as in the product). */}
            <Mark size={40} sparkle style={{transform: `scale(${f < T_DONE ? 1 + 0.05 * Math.sin((rf / 48) * Math.PI * 2) : 1})`}} />
          </div>
          <div style={{flex: 1, minWidth: 0}}>
            <div style={{display: 'flex', alignItems: 'center', gap: 12, height: 52}}>
              <span style={{font: `600 24px ${FONT.ui}`, color: C.textStrong}}>Assistant</span>
              <span
                style={{
                  font: `500 17px ${FONT.ui}`,
                  color: C.text2,
                  padding: '4px 12px',
                  borderRadius: 999,
                  background: C.surface2,
                  border: `1px solid ${C.border}`,
                }}
              >
                IBM Granite 3.3 2B Instruct · local
              </span>
            </div>

            <div style={{position: 'relative', minHeight: 330}}>
              {/* B1 Thinking */}
              <div style={{position: 'absolute', top: 8, display: 'flex', alignItems: 'baseline', gap: 10, opacity: think}}>
                <Shimmer frame={rf} text="Thinking" size={25} />
                <span style={{font: `400 19px ${FONT.ui}`, color: C.muted}}>· 1 s</span>
              </div>

              {/* B2 Sources fly in */}
              <div style={{opacity: search, paddingTop: 8}}>
                <div style={{display: 'flex', alignItems: 'center', gap: 12, font: `400 21px ${FONT.ui}`, color: C.text2, marginBottom: 14}}>
                  {found < 1 ? <IndexLines frame={rf} width={24} /> : null}
                  {found > 0 ? (
                    <svg width="22" height="22" viewBox="0 0 14 14" style={{opacity: found}}>
                      <circle cx="7" cy="7" r="6.2" fill={C.accentSoft} stroke={C.accentSoftBorder} />
                      <path d="M4.3 7.2l1.8 1.8 3.6-3.8" fill="none" stroke={C.accent} strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
                    </svg>
                  ) : null}
                  <span>{found > 0.5 ? '8 sources from your index' : 'Searching the index'}</span>
                </div>
                <div style={{display: 'flex', flexWrap: 'wrap', gap: 10}}>
                  {SOURCES.map((s, i) => (
                    <SourceCard key={s.name} s={s} at={T_SEARCH + 4 + i * 7} f={f} />
                  ))}
                </div>
              </div>

              {/* B4 Stream + glowing caret */}
              <p style={{margin: '24px 0 0', font: `400 26px/1.6 ${FONT.ui}`, color: C.text, minHeight: 125}}>
                {tokens}
                {streaming ? <Caret frame={rf} height={30} opacity={1 - caretOut} /> : null}
              </p>
              <div
                style={{
                  marginTop: 14,
                  display: 'flex',
                  gap: 18,
                  alignItems: 'center',
                  font: `400 17px ${FONT.mono}`,
                  color: C.muted,
                  opacity: footer,
                  transform: `translateY(${(1 - footer) * 8}px)`,
                }}
              >
                <span style={{color: C.text2}}>Sources (8)</span>
                <span>133.4 tokens/s · GPU · RTX 5080</span>
              </div>
            </div>
          </div>
        </div>
      </FrontCard>

      <Kicker index={6} label="AI chat" />
    </Stage>
  );
};
