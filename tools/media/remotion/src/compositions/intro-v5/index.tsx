import React from 'react';
import {Composition} from 'remotion';
import '../../shared/fonts';
import {VIDEO} from '../../shared/theme';
import {Intro} from './Intro';
import timeline from './timeline.json';

export const IntroV5Composition: React.FC = () => (
  <Composition id="IntroV5" component={Intro} durationInFrames={timeline.totalFrames}
    fps={timeline.fps} width={VIDEO.width} height={VIDEO.height} defaultProps={{voice: true}} />
);
