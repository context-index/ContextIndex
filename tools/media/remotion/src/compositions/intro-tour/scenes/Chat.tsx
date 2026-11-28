import React from 'react';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {C} from '../../../shared/theme';
import {SHOTS} from '../shots';
import {Card, ProductWindow, Stage, useTour} from '../components/Tour';

const ANSWER_W = 760;
const ANSWER_H = (SHOTS['chat-answer'].h * ANSWER_W) / SHOTS['chat-answer'].w;

/**
 * The chat page dims behind; the real answer of the local model (a capture) is revealed top to bottom behind a glowing teal edge, as
 * if it streamed (B4); then its cited passages and the footer (sources, tokens per second) fly in (B2).
 */
export const Chat: React.FC<{duration: number}> = ({duration}) => {
  const {f, enter, drift} = useTour(duration);
  const reveal = progress(f, 34, 64, (x) => x);
  const edge = reveal > 0 && reveal < 1 ? 1 : 0;
  return (
    <Stage>
      <ProductWindow shot="chat-page" url="localhost/chat" enter={enter} drift={drift} back={progress(f, 26, 20) * 0.6}
        cam={{x: 0, y: 0, zoom: 1.02}} />
      <Card shot="chat-answer" at={26} x={1060} y={150} width={ANSWER_W} reveal={Math.max(0.04, reveal)} tilt={-8}>
        <div
          style={{
            position: 'absolute',
            left: 0,
            right: 0,
            top: reveal * ANSWER_H - 3,
            height: 4,
            background: C.accent,
            boxShadow: '0 0 24px 6px rgba(94,234,212,0.55)',
            opacity: edge,
          }}
        />
      </Card>
      <Card shot="chat-sources" at={100} x={1000} y={640} width={700} tilt={-8} glow="violet" />
      <Caption
        index={5}
        kicker="AI chat"
        lines={['Ask your codebase.', {text: 'Answers with sources.', accent: true}]}
        sub="A local model answers from your own index and cites the files and lines it used."
        start={8}
        width={660}
        size={60}
      />
    </Stage>
  );
};
