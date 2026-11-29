import React from 'react';
import {AbsoluteFill, Img, staticFile} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {Caption, Reveal} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Window} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';
import {browserMotion} from '../browserMotion';
import evidence from '../mcp-example.json';

const capture = 'shots/developers-tools.webp';
const sourceLines = evidence.document.content.trimEnd().split(/\r?\n/);

// These two apertures preserve the original heading and first two tool cards at
// readable scale. The line around the active tool and the client readout are editorial.
export const Mcp: React.FC<{duration: number}> = ({duration}) => {
  const t = useSceneFrame() / duration;
  const enter = progress(t, 0.015, 0.12);
  const result = progress(t, 0.26, 0.085);
  const open = progress(t, 0.55, 0.10, easeInOut);
  const showDocument = t >= 0.605;
  const reply = showDocument ? evidence.document : evidence.search;
  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Caption index={1} kicker="Model Context Protocol" lines={['Give your agent', {text: 'the source.', accent: true}]}
        sub="Use the same index from Codex, Claude Code or another MCP client." width={550} size={68} top={-45}>
        <Reveal at={28} style={{marginTop: 30}}>
          <div style={{font: `500 19px ${FONT.ui}`, color: C.text2, marginBottom: 7}}>Local connection · stdio</div>
          <code style={{font: `500 26px ${FONT.mono}`, color: C.accent}}>contextindex mcp</code>
        </Reveal>
      </Caption>
      <Window width={1110} height={388} url="localhost/developers" glow={0.55 * enter}
        style={{left: 721, top: 143, ...browserMotion(enter, t, open, {recess: open * 0.45})}}>
        <div style={{position: 'absolute', left: 19, top: 5, width: 290, height: 70, overflow: 'hidden'}}>
          <Img src={staticFile(capture)} alt="MCP tools" style={{width: 1820, maxWidth: 'none'}} />
        </div>
        <div style={{position: 'absolute', left: 16, top: 77, width: 1200, height: 259, overflow: 'hidden',
          transform: 'scale(0.90)', transformOrigin: '0 0'}}>
          <Img src={staticFile(capture)} alt="The read-only search_knowledge and get_document tools"
            style={{position: 'absolute', left: -12, top: -88, width: 1820, maxWidth: 'none'}} />
          <div style={{position: 'absolute', top: 6, left: mix(8, 609, open), width: 576, height: 246, boxSizing: 'border-box',
            borderRadius: 29, border: `3px solid ${C.accent}`, opacity: progress(t, 0.10, 0.08)}} />
        </div>
      </Window>
      <div role="group" aria-label="MCP tool result" data-mcp-tool={reply.tool} style={{
        position: 'absolute', top: 563, left: 719, width: 1107, height: 354, boxSizing: 'border-box', padding: '27px 34px',
        background: C.surface, border: `2px solid ${C.accent2Border}`, borderRadius: 18,
        boxShadow: '0 26px 58px rgba(0,0,0,.36)', opacity: enter, transform: `translateY(${(1 - enter) * 48}px)`,
      }}>
        <div style={{display: 'flex', alignItems: 'baseline', gap: 22, borderBottom: `1px solid ${C.borderStrong}`, paddingBottom: 17}}>
          <span style={{font: `500 23px ${FONT.ui}`, color: C.text2}}>MCP tool result</span>
          <strong style={{font: `600 29px ${FONT.mono}`, color: C.accent2Text}}>{reply.tool}</strong>
        </div>
        {showDocument ? (
          <div style={{opacity: progress(t, 0.605, 0.05)}}>
            <div style={{font: `500 23px ${FONT.mono}`, color: C.accent, margin: '15px 0 12px'}}>
              {evidence.document.arguments.path} · lines {evidence.document.startLine}–{evidence.document.endLine}
            </div>
            {sourceLines.map((line, i) => (
              <div key={i} style={{display: 'flex', gap: 18, whiteSpace: 'pre', font: `500 24px/1.36 ${FONT.mono}`}}>
                <span style={{color: C.muted}}>{evidence.document.startLine + i}</span>
                <span style={{color: C.textStrong}}>{line.replace(/\t/g, '  ')}</span>
              </div>
            ))}
          </div>
        ) : (
          <div style={{opacity: 1 - progress(t, 0.55, 0.055)}}>
            <div style={{marginTop: 24, font: `500 24px ${FONT.ui}`, color: C.text2}}>Search in Gin</div>
            <div style={{marginTop: 5, font: `500 29px ${FONT.mono}`, color: C.textStrong}}>{evidence.search.arguments.query}</div>
            <div style={{marginTop: 20, opacity: result}}>
              <div style={{font: `500 21px ${FONT.ui}`, color: C.text2}}>Source returned</div>
              <div style={{marginTop: 7, font: `500 27px ${FONT.mono}`, color: C.accent}}>{evidence.search.hit.citation}</div>
            </div>
          </div>
        )}
      </div>
    </AbsoluteFill>
  );
};
