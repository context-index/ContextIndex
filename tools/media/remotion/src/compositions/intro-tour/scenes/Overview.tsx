import React from 'react';
import {easeInOut, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

/** The Overview: the camera glides from the summary down to the project table; the system health lands in front. */
export const Overview: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const scroll = progress(f, 20, Math.max(40, duration - 30), easeInOut);
  return (
    <Stage>
      <ProductWindow shot="overview-page" url="localhost/" enter={enter} drift={drift} back={progress(f, 60, 20) * 0.45}
        cam={{x: 0, y: scroll * 900, zoom: 1}} />
      <Card shot="overview-health" at={60} x={1160} y={560} width={660} tilt={-8} />
      <Caption index={3} kicker="Overview" lines={['Every project', {text: 'at a glance.', accent: true}]}
        sub="What is indexed, how fresh it is, and what needs your attention." start={8} width={640} />
    </Stage>
  );
};
