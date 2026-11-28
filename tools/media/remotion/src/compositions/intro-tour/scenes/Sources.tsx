import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {SHOTS} from '../shots';
import {Card, ProductWindow, Ring, Stage, useTour} from '../components/Tour';

// The wizard's read-only promise on its cropped title capture (projects-wizard.webp), scaled to the card's width.
const WIZARD_W = 880;
const K = WIZARD_W / SHOTS['projects-wizard'].w;
const READ_ONLY = {left: 755 * K, top: 96 * K, right: 1672 * K, bottom: 144 * K};

/**
 * Projects and indexing in one scene: the project list; the new-project wizard (sources stay read-only) and a code folder land over it;
 * then the code folder makes way for a finished indexing run with its stages; a ring marks the read-only promise with the line's last sentence.
 */
export const Sources: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const run = progress(f, 64, 22);
  return (
    <Stage>
      <ProductWindow shot="projects-list" url="localhost/projects" enter={enter} drift={drift} back={progress(f, 24, 20) * 0.6}
        cam={{x: 0, y: progress(f, 10, 60) * 120, zoom: 1.05}} />
      <Card shot="projects-wizard" at={24} x={960} y={190} width={WIZARD_W} tilt={-8}>
        <Ring box={READ_ONLY} p={progress(f, 130, 10)} radius={12} pad={6} width={4} />
      </Card>
      <Card shot="projects-sources" at={40} x={960} y={350} width={480} tilt={-8} out={run} />
      <Card shot="indexing-run" at={64} x={1160} y={330} width={660} tilt={-8} glow="violet" />
      <Caption
        index={1}
        kicker="Projects and indexing"
        lines={['Add folders and', {text: 'Git repositories.', accent: true}]}
        sub="Indexed in the background, incrementally. Your files are only read, never modified."
        start={8}
        width={640}
      />
    </Stage>
  );
};
