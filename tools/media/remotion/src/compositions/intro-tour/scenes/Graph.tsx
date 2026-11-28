import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {C, FONT} from '../../../shared/theme';
import {Constellation, type GraphEdge, type GraphNode} from '../components/Motion';
import {Card, ProductWindow, Ring, Stage, useTour} from '../components/Tour';

// The entity of the captured explorer page (the Owner class of Spring PetClinic) and entities its relationships name on that page.
const NODES: GraphNode[] = [
  {x: 64, y: 150, t: 0, label: 'Owner', kind: 'query'},
  {x: 240, y: 62, t: 0.45, label: 'Owner.java', kind: 'file'},
  {x: 258, y: 150, t: 0.55, label: 'Person', kind: 'symbol'},
  {x: 240, y: 238, t: 0.65, label: 'findOwner', kind: 'symbol'},
  {x: 470, y: 40, t: 1.05, label: 'getAddress', kind: 'symbol'},
  {x: 486, y: 112, t: 1.15, label: 'setAddress', kind: 'symbol'},
  {x: 470, y: 184, t: 1.25, label: 'getTelephone', kind: 'symbol'},
  {x: 470, y: 262, t: 1.35, label: 'ClinicServiceTests', kind: 'file'},
  {x: 650, y: 150, t: 1.6, label: 'PetClinicConcurrencyTests', kind: 'file'},
];
// Owner: defined in Owner.java (members), inherits Person, used by findOwner and the tests.
const EDGES: GraphEdge[] = [
  [0, 1, 0.1], [0, 2, 0.2], [0, 3, 0.3], [1, 4, 0.7], [1, 5, 0.75], [1, 6, 0.8], [3, 7, 0.95], [0, 8, 1.3],
];

// Places on the cropped entity capture (explorer-entity.webp, 1900 px wide), scaled to the card's width.
const CARD_W = 800;
const K = CARD_W / 1900;
const scale = (b: {left: number; top: number; right: number; bottom: number}) => ({left: b.left * K, top: b.top * K, right: b.right * K, bottom: b.bottom * K});
const VERIFIED_IN_CODE = scale({left: 178, top: 141, right: 412, bottom: 183});
const CERTAINTY = scale({left: 846, top: 877, right: 996, bottom: 960});

/** The knowledge graph page behind; the B3 constellation connects one class to what the index knows about it; then the entity with its certainty. */
export const Graph: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const graph = progress(f, 24, 20);
  const seconds = Math.max(0, (f - 28) / 30) * 1.1;
  const entity = progress(f, 84, 20);
  return (
    <Stage>
      <ProductWindow shot="graph-knowledge" url="localhost/graph/knowledge" enter={enter} drift={drift} back={graph * 0.6}
        cam={{x: 0, y: progress(f, 10, 80) * 300, zoom: 1}} />
      <div
        style={{
          position: 'absolute',
          left: 1000,
          top: 330,
          width: 820,
          padding: '24px 30px 20px',
          borderRadius: 22,
          background: C.surface,
          border: `1px solid ${C.borderStrong}`,
          boxShadow: '0 40px 100px rgba(0,0,0,0.7), 0 0 0 1px rgba(94,234,212,0.08)',
          opacity: graph * (1 - entity),
          transform: `translateY(${(1 - graph) * 50 + entity * 40}px) scale(${0.96 + 0.04 * graph})`,
          filter: graph < 1 ? `blur(${(1 - graph) * 8}px)` : entity > 0 ? `blur(${entity * 6}px)` : undefined,
        }}
      >
        <div style={{display: 'flex', alignItems: 'center', gap: 12, marginBottom: 6}}>
          <span style={{font: `600 15px ${FONT.mono}`, letterSpacing: '0.14em', color: C.accent, textTransform: 'uppercase'}}>Knowledge graph</span>
          <span style={{font: `400 17px ${FONT.ui}`, color: C.muted}}>spring-petclinic · how Owner connects</span>
        </div>
        <Constellation seconds={seconds} width={760} nodes={NODES} edges={EDGES} />
      </div>
      <Card shot="explorer-entity" at={84} x={1020} y={250} width={CARD_W} tilt={-8}>
        <Ring box={VERIFIED_IN_CODE} p={progress(f, 100, 10)} radius={14} pad={5} width={4} />
        <Ring box={CERTAINTY} p={progress(f, 108, 10)} radius={14} pad={5} width={4} />
      </Card>
      <Caption
        index={3}
        kicker="Knowledge graph"
        lines={['How your code', {text: 'connects.', accent: true}]}
        sub="Services, classes, endpoints and tables, each relationship with a certainty."
        start={8}
        width={640}
      />
    </Stage>
  );
};
