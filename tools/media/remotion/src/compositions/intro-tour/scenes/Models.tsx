import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {TITLE_BAR} from '../../../shared/components/Window';
import {SHOTS} from '../shots';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

/** Local AI models: the status (chat enabled, default model loaded); a model card while it loads, then loaded on the device. */
export const Models: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const swap = progress(f, 70, 14);
  return (
    <Stage>
      {/* The status crop is short (down to the runtime): a shorter window, so no empty page shows below it. */}
      <ProductWindow shot="ai-models-status" url="localhost/admin/ai-models" enter={enter} drift={drift} back={progress(f, 30, 20) * 0.5}
        cam={{x: 0, y: 0, zoom: 1}} top={150} height={SHOTS['ai-models-status'].h * (1060 / SHOTS['ai-models-status'].w) + TITLE_BAR} />
      <Card shot="ai-models-loading" at={30} x={1000} y={600} width={840} out={swap} tilt={-8} />
      <Card shot="ai-models-idle" at={70} x={1000} y={560} width={840} tilt={-8} glow="violet" />
      <Caption index={8} kicker="Local AI models" lines={['Your CPU', {text: 'or your GPU.', accent: true}]}
        sub="You choose which models to load. Nothing leaves your machine." start={8} width={640} />
    </Stage>
  );
};
