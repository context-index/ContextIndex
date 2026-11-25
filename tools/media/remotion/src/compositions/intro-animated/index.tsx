import React from 'react';
import {Composition} from 'remotion';
import '../../shared/fonts';
import {VIDEO} from '../../shared/theme';
import {Intro, introSchemaDefaults, TOTAL_FRAMES} from './Intro';

/** The animated intro v5 (about 64 s): v2's look, v4's script, the Jesse voice-over (muxed in after a muted render). */
export const IntroAnimatedComposition: React.FC = () => (
  <Composition id="IntroAnimated" component={Intro} durationInFrames={TOTAL_FRAMES} fps={VIDEO.fps} width={VIDEO.width} height={VIDEO.height}
    defaultProps={introSchemaDefaults} />
);
