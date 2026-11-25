import React from 'react';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Kicker, ProductWindow, Ring, Stage, VIEW} from '../components/Stage';
import {Shot} from '../../../shared/components/Window';

// Places on the raw Impact Analysis capture ("If I change owners, what breaks?", Spring PetClinic), capture pixels.
const VISITS = {left: 1204, top: 1292, right: 1538, bottom: 1418};
const EVIDENCE = {left: 1596, top: 1236, right: 2316, bottom: 1372};

/** Impact Analysis: from the question in the title, the camera settles on the dependency graph and its evidence. */
export const Impact: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const enter = progress(f, 0, 26);
  const drift = progress(f, 0, duration, (x) => x);
  const glide = progress(f, 18, 46, easeInOut);
  const ringA = progress(f, 58, 12);
  const ringB = progress(f, 66, 12);
  const cam = {x: mix(0, 440, glide), y: mix(0, 900, glide), zoom: mix(1, 1.16, glide)};
  return (
    <Stage>
      <ProductWindow url="localhost/impact" enter={enter} drift={drift} from="left">
        <Shot src="shots/impact.webp" w={2400} h={2494} viewW={VIEW.w} viewH={VIEW.h} cam={cam}>
          <Ring box={VISITS} p={ringA} radius={22} pad={8} />
          <Ring box={EVIDENCE} p={ringB} radius={22} pad={8} />
        </Shot>
      </ProductWindow>
      <Kicker index={5} label="Impact analysis" />
    </Stage>
  );
};
