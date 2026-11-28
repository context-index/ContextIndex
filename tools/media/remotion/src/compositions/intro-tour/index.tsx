import React from 'react';
import {Composition} from 'remotion';
import '../../shared/fonts';
import {VIDEO} from '../../shared/theme';
import {Intro, introSchemaDefaults, TOTAL_FRAMES} from './Intro';

/** The two-minute intro tour (style of intro v2, built-in features only, Will voice-over muxed in after a muted render). */
export const IntroTourComposition: React.FC = () => (
  <Composition id="IntroTour" component={Intro} durationInFrames={TOTAL_FRAMES} fps={VIDEO.fps} width={VIDEO.width} height={VIDEO.height}
    defaultProps={introSchemaDefaults} />
);
