import React from 'react';
import {FeatureClipCompositions} from './compositions/feature-clip';
import {IntroAnimatedComposition} from './compositions/intro-animated';
import {IntroFootageComposition} from './compositions/intro-footage';
import {IntroNarratedCompositions} from './compositions/intro-narrated';
import {IntroTourComposition} from './compositions/intro-tour';
import {IntroV5Composition} from './compositions/intro-v5';
import {TutorialLoadChatModelComposition} from './compositions/tutorial-load-chat-model';

/**
 * Every composition of the project. Each one lives in src/compositions/<id>/ with its own registration (index.tsx) and reads its inputs
 * from public/<id>/ (the renderer is started with --public-dir public/<id>; tools/media/videos/videos.registry.json). This file only
 * lists them: a change here affects no composition.
 */
export const RemotionRoot: React.FC = () => (
  <>
    <IntroAnimatedComposition />
    <IntroFootageComposition />
    <IntroNarratedCompositions />
    <IntroTourComposition />
    <IntroV5Composition />
    <FeatureClipCompositions />
    <TutorialLoadChatModelComposition />
  </>
);
