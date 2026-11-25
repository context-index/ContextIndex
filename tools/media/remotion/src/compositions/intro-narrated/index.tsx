import React from 'react';
import {Composition} from 'remotion';
import '../../shared/fonts';
import {VIDEO} from '../../shared/theme';
import {Intro, introSchemaDefaults, TOTAL_FRAMES} from './Intro';

/** The narrated intro v2 (about 50 s, Kokoro voice-over): picture with the voice, and the same with burned-in subtitles. */
export const IntroNarratedCompositions: React.FC = () => (
  <>
    <Composition id="IntroNarrated" component={Intro} durationInFrames={TOTAL_FRAMES} fps={VIDEO.fps} width={VIDEO.width} height={VIDEO.height}
      defaultProps={introSchemaDefaults} />
    <Composition id="IntroNarratedCaptions" component={Intro} durationInFrames={TOTAL_FRAMES} fps={VIDEO.fps} width={VIDEO.width} height={VIDEO.height}
      defaultProps={{...introSchemaDefaults, captions: true}} />
  </>
);
