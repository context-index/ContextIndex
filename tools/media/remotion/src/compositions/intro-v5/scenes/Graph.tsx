import React from 'react';
import {AbsoluteFill} from 'remotion';
import {easeCard, easeInOut, mix, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Window} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';
import {Constellation, type GraphEdge, type GraphNode} from '../../intro-tour/components/Motion';
import {Ring} from '../../intro-tour/components/Tour';
import {GinCapture} from './GinCapture';

// Both calls appear in search/page. Gin v1.12.0, routergroup.go:156–162 and the
// showcase project's kn_relations agree on the targets, evidence lines and exact resolution.
const calls = [
  {name: 'handle', line: 158, t: 0.40, y: 65, edgeTime: 0.08},
  {name: 'returnObj', line: 161, t: 1.45, y: 216, edgeTime: 1.13},
];
const nodes: GraphNode[] = [
  {label: 'RouterGroup.Match', kind: 'query', t: 0, x: 167, y: 138},
  ...calls.map(call => ({label: `RouterGroup.${call.name}`, kind: 'symbol' as const, x: 472, y: call.y, t: call.t})),
];
const edges: GraphEdge[] = calls.map((call, i) => [0, i + 1, call.edgeTime]);

// The search camera isolates the actual result and its section title. Neither capture slice contains another project's results.
const MatchResult: React.FC<{time: number}> = ({time}) => (
  <div style={{position: 'absolute', width: 840, height: 452, left: 40, top: 21, borderRadius: 27, overflow: 'hidden',
    background: C.surface, border: `2px solid ${C.border}`, transformOrigin: '0 0', transform: 'scale(1.18)'}}>
    <GinCapture shot="search-page" box={[996, 654, 840, 144]} style={{left: -2, top: -2}} />
    <GinCapture shot="search-page" box={[1035, 1258, 763, 302]} style={{left: 37, top: 136}} />
    <Ring box={{left: 208, top: 158, right: 296, bottom: 198}}
      p={progress(time, 0.091, 0.042) * (1 - progress(time, 0.181, 0.025))} radius={11} pad={4} width={3} />
  </div>
);

const chip: React.CSSProperties = {display: 'inline-flex', alignItems: 'center', justifyContent: 'center', borderRadius: 12,
  font: `600 23px ${FONT.mono}`, height: 37, padding: '0 14px', border: `2px solid ${C.borderStrong}`, background: C.surface2, color: C.text2};

const Entity: React.FC<{time: number}> = ({time}) => {
  const scroll = progress(time, 0.36, 0.224, easeInOut);
  const cameraY = mix(23, 603, scroll);
  const longRing = progress(time, 0.255, 0.048) * (1 - progress(time, 0.369, 0.06));
  return (
    <div style={{position: 'absolute', left: 0, top: 0, width: 1115, height: 1175, color: C.text,
      background: C.bg, transformOrigin: '0 0', fontFamily: FONT.ui, transform: `scale(1.052) translate(-22px, ${-cameraY}px)`}}>
      {/* EntityPage's header binds name, kind, certainty, qualified name and projects to the selected definition. */}
      <div style={{position: 'absolute', left: 60, top: 50, font: `600 59px/1.25 ${FONT.display}`, color: C.textStrong}}>Match</div>
      <span style={{...chip, position: 'absolute', left: 60, top: 142, color: C.accent, background: C.accentSoft, borderColor: C.accentSoftBorder}}>method</span>
      <GinCapture shot="explorer-entity" box={[176, 140, 238, 45]} style={{left: 194, top: 140}} />
      <span style={{position: 'absolute', left: 448, top: 146, color: C.text2, font: `500 25px ${FONT.mono}`}}>gin.RouterGroup.Match</span>
      <span style={{position: 'absolute', left: 60, top: 202, color: C.muted, fontSize: 26}}>Projects: gin</span>
      <Ring box={{left: 196, top: 142, right: 430, bottom: 181}} p={longRing} radius={22} pad={5} width={3} />

      {/* These static controls and headings are identical on the two entity pages. The original tab count is excluded. */}
      <GinCapture shot="explorer-entity" box={[52, 274, 1020, 206]} style={{left: 52, top: 274}} />
      <GinCapture shot="explorer-entity" box={[60, 499, 251, 88]} style={{left: 60, top: 499}} />
      <span style={{position: 'absolute', left: 319, top: 527, font: `600 23px ${FONT.ui}`, color: C.text2}}>3</span>
      <div style={{position: 'absolute', left: 311, top: 580, width: 46, height: 4, background: C.accent}} />
      <GinCapture shot="explorer-entity" box={[371, 499, 695, 88]} style={{left: 357, top: 499}} />
      <div style={{position: 'absolute', left: 60, top: 616, width: 984, height: 499, boxSizing: 'border-box', overflow: 'hidden',
        background: C.surface, border: `2px solid ${C.border}`, borderRadius: 26}}>
        <div style={{position: 'absolute', left: 40, top: 34, font: `600 31px ${FONT.ui}`, color: C.textStrong}}>Outgoing (2)</div>
        <GinCapture shot="explorer-entity" box={[62, 694, 980, 155]} style={{left: 0, top: 76}} />
        {calls.map((call, i) => {
          const y = 231 + 132 * i;
          const ringAt = i === 0 ? 0.644 : 0.767;
          const ring = progress(time, ringAt, 0.046) * (i === 0 ? 1 - progress(time, 0.755, 0.04) : 1);
          return (
            <div key={call.name} style={{position: 'absolute', left: 0, right: 0, top: y, height: 131,
              borderTop: `2px solid ${C.border}`, background: C.surface}}>
              <span style={{position: 'absolute', left: 40, top: 47, font: `500 24px ${FONT.mono}`}}>calls</span>
              <div style={{position: 'absolute', left: 240, top: 22, display: 'flex', alignItems: 'center', gap: 16}}>
                <span style={{color: C.accent, fontSize: 28}}>{call.name}</span><span style={chip}>method</span>
              </div>
              <span style={{position: 'absolute', left: 240, top: 72, font: `500 24px ${FONT.mono}`, color: C.accent}}>
                gin/code/routergroup.go:{call.line}
              </span>
              <GinCapture shot="explorer-entity" box={[844, 876, 155, 44]} style={{left: 782, top: 25}} />
              <span style={{position: 'absolute', left: 784, top: 74, fontSize: 21, fontWeight: 550, color: C.accent,
                background: C.accentSoft, border: `2px solid ${C.accentSoftBorder}`, padding: '2px 14px', borderRadius: 21}}>✓ exact</span>
              <Ring box={{left: 784, top: 26, right: 936, bottom: 67}} p={ring} radius={22} pad={4} width={3} />
            </div>
          );
        })}
      </div>
    </div>
  );
};

export const Graph: React.FC<{duration: number}> = ({duration}) => {
  const time = useSceneFrame() / duration;
  const enter = progress(time, 0.01, 0.09);
  const opened = time >= 0.208;
  const graphIn = progress(time, 0.38, 0.09, easeCard);
  const seconds = 2.14 * progress(time, 0.452, 0.387, x => x);
  const focus = progress(time, 0.22, 0.13, easeInOut);
  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Window width={1106} height={607} url={opened ? 'localhost/explore/entity?key=method%3Agin.routergroup.match' : 'localhost/search'}
        glow={0.5 * enter} style={{left: 719, top: 120, opacity: enter, transformOrigin: '18% 40%',
          transform: `translateY(${(1 - enter) * 44}px) rotateY(${mix(-12, -3, focus)}deg) rotateX(${mix(3.5, 1, focus)}deg)`}}>
        <div style={{position: 'absolute', inset: 0, overflow: 'hidden', background: C.bg,
          opacity: opened ? progress(time, 0.208, 0.042) : 1 - progress(time, 0.184, 0.024)}}>
          {opened ? <Entity time={time} /> : <MatchResult time={time} />}
        </div>
      </Window>
      {/* B3 sits outside the browser. Each branch lands on the named target of a visible table row. */}
      <div style={{position: 'absolute', left: 750, top: 716, width: 1070, opacity: graphIn,
        transform: `translateY(${(1 - graphIn) * 25}px)`}}>
        <Constellation seconds={seconds} width={1050} nodes={nodes} edges={edges} />
      </div>
      <Caption index={5} kicker="Knowledge graph" lines={['Follow the', {text: 'function calls.', accent: true}]}
        sub="Two calls lead back to Gin’s route registration code." width={558} size={68} />
    </AbsoluteFill>
  );
};
