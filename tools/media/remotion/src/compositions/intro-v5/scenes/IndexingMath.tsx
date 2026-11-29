import React from 'react';
import {progress} from '../../../shared/anim';
import {C, FONT} from '../../../shared/theme';

// The fragments, formulas and dashed links come from the website hero. Drive their
// position from scene time so a Studio seek and an encoded frame draw the same field.
const fragments = [
  {text: 'README.md', x: 86, y: 38, width: 137},
  {text: '#L90-L135', x: 382, y: 27, width: 145},
  {text: 'embed(text)', x: 249, y: 153, width: 166},
];
const formulas = [
  {text: 'e = (1/n) Σ hᵢ', label: 'mean pooling', x: 107, y: 102},
  {text: 'v̂ = v / ‖v‖₂', label: 'L2 normalisation', x: 392, y: 99},
  {text: 'cos θ = a·b / (‖a‖‖b‖)', label: 'cosine similarity', x: 250, y: 233},
];
const links = [[0, 0], [1, 1], [0, 2], [1, 2], [2, 2]] as const;

export const IndexingMath: React.FC<{time: number}> = ({time}) => {
  const show = progress(time, 0.08, 0.15);
  const link = progress(time, 0.27, 0.20);
  const embed = progress(time, 0.41, 0.16);
  const angle = time * Math.PI * 2;
  const chips = fragments.map((chip, i) => ({
    ...chip, x: chip.x + 7 * Math.sin(angle + i), y: chip.y + 5 * Math.cos(angle + i * 2),
  }));
  return (
    <svg aria-label="Embedding and vector formulas from the ContextIndex website" width="550" height="300"
      viewBox="0 0 520 275" style={{position: 'absolute', left: 99, top: 653, opacity: show, overflow: 'visible'}}>
      <g stroke={C.accent2} strokeWidth="1.6" strokeDasharray="3 4" strokeDashoffset={-time * 32} opacity={link * 0.76}>
        {links.map(([f, c]) => <line key={`${f}-${c}`} x1={formulas[f].x} y1={formulas[f].y - 9}
          x2={chips[c].x} y2={chips[c].y} />)}
      </g>
      {chips.map(({text, x, y, width}) => (
        <g key={text} transform={`translate(${x} ${y})`}>
          <rect x={-width / 2} y={-17} width={width} height={34} rx="8" fill={C.surface}
            stroke={C.accent} strokeWidth="1.5" strokeOpacity={0.72 + 0.22 * embed} />
          <text textAnchor="middle" dominantBaseline="central" fill={C.accent}
            style={{font: `500 19px ${FONT.mono}`}}>{text}</text>
        </g>
      ))}
      {formulas.map(({text, label, x, y}, i) => (
        <g key={label} transform={`translate(${x} ${y})`} textAnchor="middle" opacity={i === 2 ? embed : 0.83 + 0.17 * embed}
          stroke={C.bg} strokeWidth="6" strokeLinejoin="round" paintOrder="stroke">
          <text fill={C.accent2Text} style={{font: `italic 500 26px ${FONT.ui}`}}>{text}</text>
          <text y="24" fill={C.accent2Text} style={{font: `500 17px ${FONT.ui}`}}>{label}</text>
        </g>
      ))}
      <g transform="translate(437 249)" opacity={embed}>
        <g fill="none" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
          <path stroke={C.accent} d="M0 0 43 -42 m-9 2 9 -2 -2 9" />
          <path stroke={C.accent2Text} d="M0 0 58 -7 m-8 -5 8 5 -7 6" />
          <path stroke={C.text2} d="M15 -15 A21 21 0 0 1 21 -3" />
        </g>
        <circle r="3" fill={C.text} />
        <text x="24" y="-11" fill={C.text2} style={{font: `italic 16px ${FONT.ui}`}}>θ</text>
      </g>
    </svg>
  );
};
