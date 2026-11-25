import React from 'react';
import {Composition} from 'remotion';
import {FEATURE_CLIP_FRAMES, FeatureClip, featureClipDefaults} from './FeatureClip';

/** The multilingual feature clip (10 s, no voice): rendered once per language with the prop `lang`. */
export const FeatureClipCompositions: React.FC = () => (
  <Composition id="FeatureClip" component={FeatureClip} durationInFrames={FEATURE_CLIP_FRAMES} fps={30} width={1920} height={1080}
    defaultProps={featureClipDefaults} />
);
