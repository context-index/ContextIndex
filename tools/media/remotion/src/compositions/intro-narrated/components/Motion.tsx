// Ports of the motion gallery's "AI is working" animations (B1, B3, B4, B6) to frame-driven React.
// Every value is a function of the frame number, so renders are deterministic and can be scrubbed in the Studio.
import React from 'react';
import {interpolate} from 'remotion';
import {C, FONT} from '../../../shared/theme';

const clamp = (v: number) => Math.min(1, Math.max(0, v));

/** B1 Shimmer "Thinking": a light band runs through the label (2.2 s per pass). */
export const Shimmer: React.FC<{frame: number; text: string; size: number; weight?: number}> = ({frame, text, size, weight = 550}) => {
  const cycle = 66;
  const pos = 100 - ((frame % cycle) / cycle) * 100;
  return (
    <span
      style={{
        font: `${weight} ${size}px ${FONT.ui}`,
        background: `linear-gradient(100deg, ${C.muted} 0 38%, ${C.textStrong} 50%, ${C.muted} 62% 100%)`,
        backgroundSize: '300% 100%',
        backgroundPosition: `${pos}% 0`,
        WebkitBackgroundClip: 'text',
        backgroundClip: 'text',
        color: 'transparent',
      }}
    >
      {text}
    </span>
  );
};

/** B6 Index-line indicator: the logo's three lines extend and retract in turn, the violet dot breathes (1.3 s). */
export const IndexLines: React.FC<{frame: number; width: number}> = ({frame, width}) => {
  const cycle = 39;
  const wave = (delay: number) => 0.5 - 0.5 * Math.cos(((frame - delay) / cycle) * Math.PI * 2);
  const lines = ['M2 3.5h20', 'M2 10h13', 'M2 16.5h6'];
  const d = wave(12.6);
  return (
    <svg width={width} height={(width * 20) / 26} viewBox="0 0 26 20" fill="none" style={{overflow: 'visible', flex: 'none'}}>
      {lines.map((p, i) => {
        const w = wave(i * 4.2);
        return (
          <path
            key={p}
            d={p}
            pathLength={1}
            stroke={C.text2}
            strokeWidth={3}
            strokeLinecap="round"
            strokeDasharray="1 1"
            strokeDashoffset={0.45 * (1 - w)}
            opacity={0.5 + 0.5 * w}
          />
        );
      })}
      <circle cx={15} cy={16.5} r={2.4} fill={C.accent2} opacity={0.5 + 0.5 * d} transform={`translate(15 16.5) scale(${0.6 + 0.4 * d}) translate(-15 -16.5)`} />
    </svg>
  );
};

/** B4 glowing caret: 2 px teal bar with a soft glow that breathes (1.1 s), no hard blink. */
export const Caret: React.FC<{frame: number; height: number; width?: number; opacity?: number}> = ({frame, height, width = 3, opacity = 1}) => {
  const breathe = 0.65 + 0.35 * Math.cos((frame / 33) * Math.PI * 2);
  return (
    <span
      style={{
        display: 'inline-block',
        width,
        height,
        marginLeft: 3,
        verticalAlign: '-0.2em',
        borderRadius: 2,
        background: C.accent,
        boxShadow: `0 0 ${height * 0.5}px ${height * 0.06}px rgba(94,234,212,0.55)`,
        opacity: breathe * opacity,
      }}
    />
  );
};

/** B4 token: fades in from a slight blur over ~8 frames (the gallery's 0.26 s). */
export const tokenStyle = (frame: number, at: number): React.CSSProperties => {
  const p = clamp((frame - at) / 8);
  return {opacity: p, filter: p < 1 ? `blur(${(1 - p) * 2.5}px)` : undefined};
};

// ---------- B3 Constellation ----------

type Node = {x: number; y: number; t: number; label: string; kind: 'file' | 'symbol' | 'query'};
const NODES: Node[] = [
  {x: 64, y: 150, t: 0, label: 'your question', kind: 'query'},
  {x: 232, y: 62, t: 0.45, label: 'gin.go', kind: 'file'},
  {x: 250, y: 150, t: 0.55, label: 'routergroup.go', kind: 'file'},
  {x: 232, y: 238, t: 0.65, label: 'doc.md', kind: 'file'},
  {x: 452, y: 52, t: 1.05, label: 'Engine', kind: 'symbol'},
  {x: 468, y: 140, t: 1.15, label: 'RouterGroup', kind: 'symbol'},
  {x: 452, y: 228, t: 1.25, label: 'Match()', kind: 'symbol'},
  {x: 660, y: 70, t: 1.5, label: 'addRoute', kind: 'symbol'},
  {x: 676, y: 152, t: 1.6, label: 'methodTree', kind: 'symbol'},
  {x: 660, y: 236, t: 1.7, label: 'c.Param()', kind: 'symbol'},
];
const EDGES: [number, number, number][] = [
  [0, 1, 0.1], [0, 2, 0.2], [0, 3, 0.3], [1, 4, 0.7], [2, 5, 0.75], [2, 6, 0.8], [3, 5, 0.85],
  [4, 7, 1.15], [5, 7, 1.2], [7, 8, 1.3], [6, 9, 1.35], [8, 9, 1.45],
];

/**
 * B3 Constellation: the question (violet) connects to the passages and entities the search found; edges draw, nodes light up.
 * One clock (`seconds`) drives every edge and node, like the gallery's registered --b3t property.
 */
export const Constellation: React.FC<{seconds: number; width: number}> = ({seconds, width}) => {
  const W = 820;
  const H = 290;
  return (
    <svg viewBox={`0 0 ${W} ${H}`} width={width} height={(width * H) / W} fill="none" style={{overflow: 'visible'}}>
      {EDGES.map(([a, b]) => (
        <line key={`b${a}-${b}`} x1={NODES[a].x} y1={NODES[a].y} x2={NODES[b].x} y2={NODES[b].y} stroke={C.borderStrong} strokeWidth={1.4} />
      ))}
      {EDGES.map(([a, b, d]) => {
        const p = clamp((seconds - d) / 0.4);
        return (
          <line
            key={`e${a}-${b}`}
            x1={NODES[a].x}
            y1={NODES[a].y}
            x2={NODES[b].x}
            y2={NODES[b].y}
            pathLength={1}
            stroke={C.accent}
            strokeWidth={2.2}
            strokeLinecap="round"
            strokeDasharray="1 1"
            strokeDashoffset={1 - p}
            opacity={p > 0 ? 0.9 : 0}
          />
        );
      })}
      {NODES.map((n, i) => {
        const q = n.kind === 'query';
        const p = q ? 1 : clamp((seconds - n.t) / 0.22);
        const lp = q ? 1 : clamp((seconds - n.t - 0.05) / 0.3);
        const r = q ? 9 : 7;
        const halo = q ? 0.5 + 0.5 * Math.cos(seconds * Math.PI * 1.4) : interpolate(seconds - n.t, [0, 0.15, 0.6], [0, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
        const labelLeft = i === 0;
        return (
          <g key={n.label}>
            {!q ? <circle cx={n.x} cy={n.y} r={r} fill={C.surface} stroke={C.borderStrong} strokeWidth={1.6} /> : null}
            <circle cx={n.x} cy={n.y} r={r + 10} fill={q ? C.accent2 : C.accent} opacity={0.18 * halo} />
            <circle
              cx={n.x}
              cy={n.y}
              r={r}
              fill={q ? C.accent2 : C.accent}
              transform={`translate(${n.x} ${n.y}) scale(${p}) translate(${-n.x} ${-n.y})`}
            />
            <text
              x={labelLeft ? n.x : n.x + 16}
              y={labelLeft ? n.y + 34 : n.y + 6}
              textAnchor={labelLeft ? 'middle' : 'start'}
              fill={q ? C.accent2Text : n.kind === 'file' ? C.text : C.text2}
              opacity={lp}
              stroke={C.surface}
              strokeWidth={7}
              strokeLinejoin="round"
              paintOrder="stroke"
              style={{font: `${n.kind === 'file' ? 500 : 500} 17px ${n.kind === 'symbol' || n.kind === 'file' ? FONT.mono : FONT.ui}`}}
            >
              {n.label}
            </text>
          </g>
        );
      })}
    </svg>
  );
};

export const CONSTELLATION_NODES = NODES.length - 1;
export const nodesLit = (seconds: number) => NODES.filter((n) => n.kind !== 'query' && seconds >= n.t).length;
