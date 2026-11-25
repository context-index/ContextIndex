import React from 'react';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Kicker, ProductWindow, Stage, VIEW} from '../components/Stage';
import {Shot, TITLE_BAR, Window} from '../../../shared/components/Window';

/** The dashboard overview slides in and the camera glides down from the hero to the stat tiles; the system monitor sits behind it. */
export const Overview: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const enter = progress(f, 0, 32);
  const back = progress(f, 6, 40);
  const drift = progress(f, 0, duration, (x) => x);
  const scroll = progress(f, 22, 92, easeInOut);
  return (
    <Stage>
      {/* Parallax: the system monitor far behind, peeking out at the top right. */}
      <Window
        width={900}
        height={600}
        url="localhost/monitoring/system"
        style={{
          left: 1180,
          top: -10,
          opacity: 0.42 * back,
          transform: `translateX(${(1 - back) * 160 - drift * 30}px) translateZ(-420px) rotateY(${mix(-26, -18, back)}deg) rotateX(4deg)`,
        }}
      >
        <Shot src="shots/system-monitor.webp" w={2400} h={1500} viewW={900} viewH={600 - TITLE_BAR} cam={{x: 300, y: 60 + drift * 80, zoom: 1.25}} />
      </Window>
      <ProductWindow url="localhost/" enter={enter} drift={drift} from="right">
        <Shot src="shots/overview.webp" w={2400} h={2700} viewW={VIEW.w} viewH={VIEW.h} cam={{x: mix(0, 40, scroll), y: scroll * 700, zoom: mix(1, 1.035, scroll)}} />
      </ProductWindow>
      <Kicker index={1} label="Dashboard" />
    </Stage>
  );
};
