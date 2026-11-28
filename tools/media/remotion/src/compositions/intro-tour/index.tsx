import React from 'react';
import {Composition} from 'remotion';
import '../../shared/fonts';
import {VIDEO} from '../../shared/theme';
import {Intro, introSchemaDefaults, TOTAL_FRAMES} from './Intro';

/** The intro tour (about 1.5 minutes, style of intro v2, dark captures of the current build; voice-over muxed in after a muted render). */
export const IntroTourComposition: React.FC = () => (
  <Composition id="IntroTour" component={Intro} durationInFrames={TOTAL_FRAMES} fps={VIDEO.fps} width={VIDEO.width} height={VIDEO.height}
    defaultProps={introSchemaDefaults} />
);
