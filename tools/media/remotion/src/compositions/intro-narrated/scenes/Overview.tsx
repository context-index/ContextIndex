import React from 'react';
import {AbsoluteFill} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Shot, TITLE_BAR, Window} from '../../../shared/components/Window';

/** The dashboard overview slides in, tilted, and the camera glides down the page; the system monitor sits behind it. */
export const Overview: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const enter = progress(f, 0, 32);
  const back = progress(f, 6, 40);
  const drift = progress(f, 0, duration, (x) => x);
  const scroll = progress(f, 20, duration - 20, easeInOut);

  const W = 1060;
  const H = 790;
  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Window
        width={900}
        height={600}
        url="localhost/monitoring/system"
        style={{
          left: 1010,
          top: 40,
          opacity: 0.5 * back,
          transform: `translateX(${(1 - back) * 160 - drift * 30}px) translateZ(-420px) rotateY(${mix(-26, -18, back)}deg) rotateX(4deg)`,
        }}
      >
        <Shot src="shots/system-monitor.webp" w={2400} h={1500} viewW={900} viewH={600 - TITLE_BAR} cam={{x: 300, y: 60 + drift * 80, zoom: 1.25}} />
      </Window>
      <Window
        width={W}
        height={H}
        url="localhost/"
        glow={enter}
        style={{
          left: 770,
          top: 150,
          opacity: enter,
          transform: `translateX(${(1 - enter) * 420 - drift * 24}px) rotateY(${mix(-24, -13, enter) + drift * 5}deg) rotateX(${mix(8, 4, enter)}deg)`,
          transformOrigin: '0% 50%',
        }}
      >
        <Shot src="shots/overview.webp" w={2400} h={2300} viewW={W} viewH={H - TITLE_BAR} cam={{x: 0, y: scroll * 560, zoom: 1}} />
      </Window>
      <Caption
        index={1}
        kicker="Dashboard"
        lines={['Index every project.', {text: 'Offline.', accent: true}]}
        sub="Code, docs and database schemas from all your repositories, on your own machine."
        start={8}
        width={640}
      />
    </AbsoluteFill>
  );
};
