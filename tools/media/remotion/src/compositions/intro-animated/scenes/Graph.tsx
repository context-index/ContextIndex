import React from 'react';
import {easeCard, easeInOut, mix, progress} from '../../../shared/anim';
import {CEdge, CNode, Constellation, nodesLit} from '../components/Motion';
import {useSceneFrame} from '../../../shared/components/Pace';
import {FrontCard, Kicker, ProductWindow, Ring, Stage, VIEW} from '../components/Stage';
import {Shot} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';

// The knowledge graph of the captured page: Spring PetClinic, table:owners. Every node and edge below is one of the
// relationships the page's evidence panel lists for owners (contains address, city, first_name, id, last_name, telephone;
// pets → owners by foreign key; idx_owners_last_name on table owners).
const NODES: CNode[] = [
  {x: 410, y: 150, t: 0, label: 'owners', kind: 'query', labelAt: 'below'},
  {x: 140, y: 70, t: 0.35, label: 'pets', kind: 'file', labelAt: 'above'},
  {x: 140, y: 236, t: 0.45, label: 'idx_owners_last_name', kind: 'file', labelAt: 'below'},
  {x: 640, y: 24, t: 0.75, label: 'id', kind: 'symbol'},
  {x: 640, y: 74, t: 0.82, label: 'first_name', kind: 'symbol'},
  {x: 640, y: 124, t: 0.89, label: 'last_name', kind: 'symbol'},
  {x: 640, y: 174, t: 0.96, label: 'address', kind: 'symbol'},
  {x: 640, y: 224, t: 1.03, label: 'city', kind: 'symbol'},
  {x: 640, y: 274, t: 1.1, label: 'telephone', kind: 'symbol'},
];
const EDGES: CEdge[] = [
  [1, 0, 0.05, 'foreign key'],
  [2, 0, 0.15, 'on table'],
  [0, 3, 0.45, 'contains'],
  [0, 4, 0.52],
  [0, 5, 0.59],
  [0, 6, 0.66],
  [0, 7, 0.73],
  [0, 8, 0.8],
];
const LIT = NODES.length - 1;
// The evidence panel's list "Relationships in view (17)" on the capture.
const LIST = {left: 1592, top: 1888, right: 2330, bottom: 2640};

/** The knowledge graph page; the camera glides to the evidence of owners while a B3 constellation draws its relationships. */
export const Graph: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const enter = progress(f, 0, 28);
  const drift = progress(f, 0, duration, (x) => x);
  const glide = progress(f, 14, 52, easeInOut);
  const card = progress(f, 42, 22, easeCard);
  const seconds = Math.max(0, (f - 50) / 30) * 1.2;
  const ring = progress(f, 74, 14);
  const cam = {x: mix(0, 450, glide), y: mix(0, 1574, glide), zoom: mix(1, 1.18, glide)};
  return (
    <Stage>
      <ProductWindow url="localhost/graph" enter={enter} drift={drift} from="right">
        <Shot src="shots/graph.webp" w={2400} h={3000} viewW={VIEW.w} viewH={VIEW.h} cam={cam}>
          <Ring box={LIST} p={ring} radius={24} />
        </Shot>
      </ProductWindow>
      <FrontCard p={card} drift={drift} style={{left: 200, top: 440, width: 760, padding: '24px 30px 22px'}}>
        <div style={{display: 'flex', alignItems: 'center', gap: 12, marginBottom: 12}}>
          <span style={{font: `600 15px ${FONT.mono}`, letterSpacing: '0.14em', color: C.accent, textTransform: 'uppercase'}}>Knowledge graph</span>
          <span style={{font: `400 17px ${FONT.ui}`, color: C.muted}}>
            table:owners · Spring PetClinic · {Math.min(LIT, nodesLit(NODES, seconds))} of {LIT}
          </span>
        </div>
        <Constellation seconds={seconds} width={700} nodes={NODES} edges={EDGES} />
      </FrontCard>
      <Kicker index={4} label="Knowledge graph" />
    </Stage>
  );
};
