import React from 'react';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Kicker, ProductWindow, Ring, Stage, VIEW} from '../components/Stage';
import {Shot} from '../../../shared/components/Window';

// Places on the raw Integrations & MCP capture (capture pixels).
const CLIENTS = {left: 602, top: 696, right: 1420, bottom: 826};
const TOOLS = {left: 560, top: 2432, right: 2336, bottom: 2650};

type Cam = {x: number; y: number; zoom: number};
const lerpCam = (a: Cam, b: Cam, t: number): Cam => ({x: mix(a.x, b.x, t), y: mix(a.y, b.y, t), zoom: mix(a.zoom, b.zoom, t)});

/** "Connect your coding agents": the camera moves in on the client choice, then glides down to the read-only MCP tools. */
export const Mcp: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const enter = progress(f, 0, 26);
  const drift = progress(f, 0, duration, (x) => x);
  const inP = progress(f, 8, 34, easeInOut);
  const down = progress(f, 60, 46, easeInOut);
  const ringA = progress(f, 30, 12) * (1 - progress(f, 58, 10));
  const ringB = progress(f, 96, 14);
  const cam = lerpCam(lerpCam({x: 0, y: 0, zoom: 1}, {x: 540, y: 120, zoom: 1.32}, inP), {x: 540, y: 2290, zoom: 1.32}, down);
  return (
    <Stage>
      <ProductWindow url="localhost/developers" enter={enter} drift={drift} from="bottom">
        <Shot src="shots/developers.webp" w={2400} h={3300} viewW={VIEW.w} viewH={VIEW.h} cam={cam}>
          <Ring box={CLIENTS} p={ringA} radius={26} />
          <Ring box={TOOLS} p={ringB} radius={26} />
        </Shot>
      </ProductWindow>
      <Kicker index={7} label="MCP" />
    </Stage>
  );
};
