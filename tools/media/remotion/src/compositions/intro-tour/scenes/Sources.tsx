import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {SHOTS} from '../shots';
import {Card, ProductWindow, Ring, Stage, useTour} from '../components/Tour';

// The wizard's read-only promise on its cropped title capture (projects-wizard.webp), scaled to the card's width.
const WIZARD_W = 880;
const K = WIZARD_W / SHOTS['projects-wizard'].w;
const READ_ONLY = {left: 755 * K, top: 96 * K, right: 1672 * K, bottom: 144 * K};

/** The project list; the new-project wizard (sources stay read-only), a code folder and the default file types land over it. */
export const Projects: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  return (
    <Stage>
      <ProductWindow shot="projects-list" url="localhost/projects" enter={enter} drift={drift} back={progress(f, 34, 20) * 0.6}
        cam={{x: 0, y: progress(f, 10, 60) * 120, zoom: 1.05}} />
      <Card shot="projects-wizard" at={30} x={960} y={200} width={WIZARD_W} tilt={-8}>
        <Ring box={READ_ONLY} p={progress(f, 124, 10)} radius={12} pad={6} width={4} />
      </Card>
      <Card shot="projects-sources" at={50} x={960} y={360} width={480} tilt={-8} />
      <Card shot="projects-filetypes" at={74} x={1462} y={330} width={400} tilt={-8} glow="violet" />
      <Caption index={1} kicker="Projects" lines={['Add folders and', {text: 'Git repositories.', accent: true}]}
        sub="Code, documentation and configuration. Read-only: your files are never changed." start={8} width={640} />
    </Stage>
  );
};
