import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption, Reveal} from '../../../shared/components/Caption';
import {C, FONT} from '../../../shared/theme';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

// The clients the narration names (docs-site/docs/getting-started/what-is-contextindex.md), the three ways into the same index, and what a
// central server adds for a team (docs-site/docs/administration/users-and-access.mdx, security-and-audit.mdx).
const CLIENTS = ['Claude Code', 'VS Code', 'Cursor'];
const DOORS = ['MCP', 'HTTP API', 'CLI'];
const TEAM = ['Sign-in', 'Roles', 'Permissions', 'Audit log'];

type Tone = 'accent' | 'violet' | 'plain';

const Chip: React.FC<{label: string; tone: Tone}> = ({label, tone}) => (
  <span
    style={{
      font: `600 21px ${FONT.mono}`,
      color: tone === 'violet' ? C.accent2Text : tone === 'accent' ? C.accent : C.text,
      padding: '8px 16px',
      borderRadius: 999,
      background: tone === 'violet' ? 'rgba(18,16,26,0.85)' : tone === 'accent' ? 'rgba(20,32,40,0.85)' : 'rgba(18,23,34,0.85)',
      border: `1px solid ${tone === 'violet' ? C.accent2Border : tone === 'accent' ? C.accentSoftBorder : C.borderStrong}`,
    }}
  >
    {label}
  </span>
);

const Row: React.FC<{at: number; labels: string[]; tone: Tone}> = ({at, labels, tone}) => (
  <Reveal at={at} style={{marginTop: 16}}>
    <div style={{display: 'flex', gap: 12, flexWrap: 'wrap'}}>
      {labels.map((l) => (
        <Chip key={l} label={l} tone={tone} />
      ))}
    </div>
  </Reveal>
);

/**
 * Coding agents and teams in one scene: the Integrations & MCP page behind, its read-only MCP tools land in front; then, for the team
 * half of the line, the user accounts with their roles and some events of the audit log replace them.
 */
export const Agents: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const team = progress(f, 134, 14);
  return (
    <Stage>
      <ProductWindow shot="developers-page" url="localhost/developers" enter={enter} drift={drift} back={progress(f, 30, 20) * 0.6}
        cam={{x: 0, y: progress(f, 20, Math.max(40, duration - 50)) * 200, zoom: 1.05}} />
      <Card shot="developers-tools" at={30} x={1000} y={500} width={860} tilt={-8} out={team} />
      <Card shot="users-accounts" at={138} x={1060} y={260} width={780} tilt={-8} />
      <Card shot="audit-rows" at={152} x={1110} y={560} width={730} tilt={-8} glow="violet" />
      <Caption
        index={7}
        kicker="Agents and teams"
        lines={['Built for your', {text: 'coding agent.', accent: true}]}
        sub="Read-only tools over MCP, an HTTP API and a command-line tool. For a team: a central server."
        start={8}
        width={660}
      >
        <div style={{marginTop: 18}}>
          <Row at={24} labels={CLIENTS} tone="violet" />
          <Row at={50} labels={DOORS} tone="accent" />
          <Row at={140} labels={TEAM} tone="plain" />
        </div>
      </Caption>
    </Stage>
  );
};
