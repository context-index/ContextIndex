import React from 'react';
import {Composition} from 'remotion';
import {Intro} from './Intro';
import timeline from './timeline.json';

/** The intro v4 (about 64 s): real recordings of the running app; the Jesse voice track is muxed in after the render. */
export const IntroFootageComposition: React.FC = () => (
  <Composition id="IntroFootage" component={Intro} durationInFrames={timeline.totalFrames} fps={timeline.fps} width={1920} height={1080} />
);
