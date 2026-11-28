import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption, Reveal} from '../../../shared/components/Caption';
import {C, FONT} from '../../../shared/theme';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

// The clients the narration names (website/docs/getting-started/what-is-contextindex.md), and the three ways into the same index.
const CLIENTS = ['Claude Code', 'VS Code', 'Cursor'];
const DOORS = ['MCP', 'HTTP API', 'CLI'];

const Chip: React.FC<{label: string; violet?: boolean}> = ({label, violet}) => (
  <span
    style={{
      font: `600 21px ${FONT.mono}`,
      color: violet ? C.accent2Text : C.accent,
      padding: '8px 16px',
      borderRadius: 999,
      background: violet ? 'rgba(18,16,26,0.85)' : 'rgba(20,32,40,0.85)',
      border: `1px solid ${violet ? C.accent2Border : C.accentSoftBorder}`,
    }}
  >
    {label}
  </span>
);

/** Integrations & MCP: the connection steps behind; the read-only MCP tools land in front; the clients and the three doors. */
export const Developers: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const glide = progress(f, 20, Math.max(40, duration - 50));
  return (
    <Stage>
      <ProductWindow shot="developers-page" url="localhost/developers" enter={enter} drift={drift} back={progress(f, 46, 20) * 0.6}
        cam={{x: 0, y: glide * 200, zoom: 1.05}} />
      <Card shot="developers-tools" at={46} x={1000} y={520} width={860} tilt={-8} />
      <Caption index={9} kicker="Developers" lines={['Built for your', {text: 'coding agent.', accent: true}]}
        sub="Read-only tools over MCP, an HTTP API and a command-line tool." start={8} width={660}>
        <Reveal at={34} style={{marginTop: 34}}>
          <div style={{display: 'flex', gap: 12, flexWrap: 'wrap'}}>
            {CLIENTS.map((c) => (
              <Chip key={c} label={c} violet />
            ))}
          </div>
        </Reveal>
        <Reveal at={110} style={{marginTop: 16}}>
          <div style={{display: 'flex', gap: 12}}>
            {DOORS.map((d) => (
              <Chip key={d} label={d} />
            ))}
          </div>
        </Reveal>
      </Caption>
    </Stage>
  );
};
