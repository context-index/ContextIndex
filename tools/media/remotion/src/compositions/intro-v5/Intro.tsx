import React from 'react';
import {AbsoluteFill, getStaticFiles, Html5Audio, Sequence, staticFile} from 'remotion';
import {Backdrop} from '../../shared/components/Backdrop';
import {Pace} from '../../shared/components/Pace';
import {Scene} from '../../shared/components/Scene';
import {Bookend} from './scenes/Bookend';
import {Chat} from './scenes/Chat';
import {Graph} from './scenes/Graph';
import {Indexing} from './scenes/Indexing';
import {Models} from './scenes/Models';
import {Search} from './scenes/Search';
import timeline from './timeline.json';

const scenes = {
  opening: {name: 'An index for local AI', component: () => <Bookend />},
  indexing: {name: 'Index the Gin repository', component: Indexing},
  search: {name: 'Search for path parameters', component: Search},
  models: {name: 'Load the local model', component: Models},
  chat: {name: 'Read the cited passage', component: Chat},
  graph: {name: 'Follow the verified calls', component: Graph},
  end: {name: 'An answer with cited sources', component: () => <Bookend closing />},
} satisfies Record<string, {name: string; component: React.ComponentType<{duration: number}>}>;

export type IntroProps = {voice: boolean};

export const Intro: React.FC<IntroProps> = ({voice}) => {
  const hasVoice = voice && !timeline.silent && getStaticFiles().some(file => file.name === 'voice.wav');
  return (
    <AbsoluteFill>
      <Backdrop />
      {timeline.scenes.map((scene, index) => {
        const {name, component: Content} = scenes[scene.id as keyof typeof scenes];
        return (
          <Sequence key={scene.id} name={name} from={scene.from} durationInFrames={scene.duration}>
            <Scene duration={scene.duration} fadeIn={index === 0 ? 0 : timeline.overlap}
              fadeOut={index === timeline.scenes.length - 1 ? 0 : timeline.overlap}>
              <Pace pace={scene.pace}><Content duration={scene.duration / scene.pace} /></Pace>
            </Scene>
          </Sequence>
        );
      })}
      {hasVoice ? <Html5Audio src={staticFile('voice.wav')} /> : null}
    </AbsoluteFill>
  );
};
