import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

/** Users & Access (accounts, roles, project permissions) behind; the audit log's title and some of its events land in front. */
export const Team: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const glide = progress(f, 16, Math.max(40, duration - 50));
  return (
    <Stage>
      <ProductWindow shot="users-page" url="localhost/admin/users" enter={enter} drift={drift} back={progress(f, 50, 20) * 0.6}
        cam={{x: 0, y: glide * 420, zoom: 1}} />
      <Card shot="audit-page" at={50} x={1060} y={300} width={780} tilt={-8} />
      <Card shot="audit-rows" at={66} x={1110} y={500} width={730} tilt={-8} glow="violet" />
      <Caption index={10} kicker="Team" lines={['On your own', {text: 'or as a team.', accent: true}]}
        sub="Sign-in, roles, project permissions and an audit log of every change." start={8} width={640} />
    </Stage>
  );
};
