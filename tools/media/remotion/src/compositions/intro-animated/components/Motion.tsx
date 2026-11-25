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

export type CNode = {
  x: number;
  y: number;
  /** Seconds on the constellation clock when the node lights up. */
  t: number;
  label: string;
  /** 'query' is the violet start node; 'file' and 'symbol' light up in teal. */
  kind: 'file' | 'symbol' | 'query';
  labelAt?: 'right' | 'below' | 'above';
};
/** [from, to, seconds when the edge starts to draw, optional edge label]. */
export type CEdge = [number, number, number, string?];

/**
 * B3 Constellation: the start node (violet) connects to the entities around it; edges draw, nodes light up.
 * One clock (`seconds`) drives every edge and node, like the gallery's registered --b3t property.
 */
export const Constellation: React.FC<{seconds: number; width: number; nodes: CNode[]; edges: CEdge[]; W?: number; H?: number}> = ({
  seconds,
  width,
  nodes,
  edges,
  W = 820,
  H = 300,
}) => (
  <svg viewBox={`0 0 ${W} ${H}`} width={width} height={(width * H) / W} fill="none" style={{overflow: 'visible'}}>
    {edges.map(([a, b]) => (
      <line key={`b${a}-${b}`} x1={nodes[a].x} y1={nodes[a].y} x2={nodes[b].x} y2={nodes[b].y} stroke={C.borderStrong} strokeWidth={1.4} />
    ))}
    {edges.map(([a, b, d]) => {
      const p = clamp((seconds - d) / 0.4);
      return (
        <line
          key={`e${a}-${b}`}
          x1={nodes[a].x}
          y1={nodes[a].y}
          x2={nodes[b].x}
          y2={nodes[b].y}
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
    {edges.map(([a, b, d, label]) =>
      label ? (
        <text
          key={`l${a}-${b}`}
          x={(nodes[a].x + nodes[b].x) / 2}
          y={(nodes[a].y + nodes[b].y) / 2 - 10}
          textAnchor="middle"
          fill={C.muted}
          opacity={clamp((seconds - d - 0.25) / 0.3)}
          stroke={C.surface}
          strokeWidth={6}
          strokeLinejoin="round"
          paintOrder="stroke"
          style={{font: `500 14px ${FONT.mono}`}}
        >
          {label}
        </text>
      ) : null,
    )}
    {nodes.map((n) => {
      const q = n.kind === 'query';
      const p = q ? 1 : clamp((seconds - n.t) / 0.22);
      const lp = q ? 1 : clamp((seconds - n.t - 0.05) / 0.3);
      const r = q ? 9 : 7;
      const halo = q
        ? 0.5 + 0.5 * Math.cos(seconds * Math.PI * 1.4)
        : interpolate(seconds - n.t, [0, 0.15, 0.6], [0, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
      const at = n.labelAt ?? 'right';
      const lx = at === 'right' ? n.x + 16 : n.x;
      const ly = at === 'right' ? n.y + 6 : at === 'below' ? n.y + 34 : n.y - 22;
      return (
        <g key={n.label}>
          {!q ? <circle cx={n.x} cy={n.y} r={r} fill={C.surface} stroke={C.borderStrong} strokeWidth={1.6} /> : null}
          <circle cx={n.x} cy={n.y} r={r + 10} fill={q ? C.accent2 : C.accent} opacity={0.18 * halo} />
          <circle cx={n.x} cy={n.y} r={r} fill={q ? C.accent2 : C.accent} transform={`translate(${n.x} ${n.y}) scale(${p}) translate(${-n.x} ${-n.y})`} />
          <text
            x={lx}
            y={ly}
            textAnchor={at === 'right' ? 'start' : 'middle'}
            fill={q ? C.accent2Text : n.kind === 'file' ? C.text : C.text2}
            opacity={lp}
            stroke={C.surface}
            strokeWidth={7}
            strokeLinejoin="round"
            paintOrder="stroke"
            style={{font: `${q ? 600 : 500} ${q ? 19 : 17}px ${FONT.mono}`}}
          >
            {n.label}
          </text>
        </g>
      );
    })}
  </svg>
);

export const nodesLit = (nodes: CNode[], seconds: number) => nodes.filter((n) => n.kind !== 'query' && seconds >= n.t).length;
