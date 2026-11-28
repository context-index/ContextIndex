import React from 'react';
import {useCurrentFrame} from 'remotion';
import {progress} from '../../../shared/anim';
import {Caption, Reveal} from '../../../shared/components/Caption';
import {C, FONT} from '../../../shared/theme';
import {IndexLines} from '../components/Motion';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

/** The indexing page with a run in progress; the finished run's stages land in front (B6 index lines beside the caption). */
export const Indexing: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const rf = useCurrentFrame();
  const glide = progress(f, 16, Math.max(40, duration - 40));
  const card = progress(f, 44, 22);
  return (
    <Stage>
      <ProductWindow shot="indexing-page" url="localhost/indexing" enter={enter} drift={drift} back={card * 0.7}
        cam={{x: 0, y: glide * 260, zoom: 1.12}} />
      <Card shot="indexing-run" at={44} x={1150} y={300} width={640} tilt={-8} />
      <Caption index={2} kicker="Indexing" lines={['Indexed in the', {text: 'background.', accent: true}]}
        sub="Incremental: only the files that changed are read again." start={8} width={640}>
        <Reveal at={30} style={{marginTop: 34}}>
          <div style={{display: 'flex', alignItems: 'center', gap: 16, font: `500 24px ${FONT.ui}`, color: C.text2}}>
            <IndexLines frame={rf} width={40} />
            Every run, live and stage by stage
          </div>
        </Reveal>
      </Caption>
    </Stage>
  );
};
