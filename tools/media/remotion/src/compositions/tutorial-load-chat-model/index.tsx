import React from 'react';
import {Composition} from 'remotion';
import {Tutorial} from './Tutorial';
import timeline from './timeline.json';

/**
 * Tutorial "How to load a chat model" (74.6 s): real recording of the running app with a drawn pointer, click ripples, highlights and
 * camera zoom, step labels; picture only, the Jesse voice track is muxed in after the render.
 */
export const TutorialLoadChatModelComposition: React.FC = () => (
  <Composition id="TutorialLoadChatModel" component={Tutorial} durationInFrames={timeline.totalFrames} fps={30} width={1920} height={1080} />
);
