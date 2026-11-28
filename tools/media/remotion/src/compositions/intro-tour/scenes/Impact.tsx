import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

/** Impact analysis: the page behind; its report (what may be affected, upstream and downstream) rises in front. */
export const Impact: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  return (
    <Stage>
      <ProductWindow shot="impact-page" url="localhost/impact" enter={enter} drift={drift} back={progress(f, 34, 20) * 0.6}
        cam={{x: 0, y: progress(f, 10, 80) * 200, zoom: 1}} />
      <Card shot="impact-report" at={34} x={1040} y={330} width={800} tilt={-8} />
      <Caption index={6} kicker="Impact analysis" lines={['Know the impact', {text: 'before you change.', accent: true}]}
        sub="Upstream and downstream, even across projects." start={8} width={660} size={62} />
    </Stage>
  );
};
