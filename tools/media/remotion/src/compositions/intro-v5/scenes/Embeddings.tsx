import React from 'react';
import {AbsoluteFill} from 'remotion';
import {easeInOut, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

// Catalog defaults from ModelCatalog. Limits are input tokens per passage.
const choices = [
  {model: 'multilingual-e5-small', use: 'Fast multilingual indexing', vector: 384, limit: '512'},
  {model: 'EmbeddingGemma 300M', use: 'Retrieval over code and prose', vector: 768, limit: '2,048'},
  {model: 'BGE-M3', use: 'Long multilingual passages', vector: 1024, limit: '8,192'},
  {model: 'Qwen3-Embedding 0.6B', use: 'The longest inputs here', vector: 1024, limit: '32,768'},
  {model: 'Snowflake Arctic Embed L v2.0', use: 'Long inputs in a 590 MB download', vector: 1024, limit: '8,192'},
];
const install = [
  ['Find a model on Hugging Face', 'Search for all-MiniLM, for example.'],
  ['Check compatibility', 'Review the ONNX file, tokenizer and checks.'],
  ['Download', 'Review license terms when prompted.'],
  ['Use this model', 'Apply the embedding profile or set it as the default.'],
];
const columns = 'minmax(0, 1.08fr) minmax(0, 1.15fr) 102px 116px';
const board: React.CSSProperties = {position: 'absolute', left: 693, top: 191, width: 1115, fontFamily: FONT.ui};

export const Embeddings: React.FC<{duration: number}> = ({duration}) => {
  const t = useSceneFrame() / duration;
  const enter = progress(t, 0.012, 0.08);
  const turn = progress(t, 0.627, 0.052, easeInOut);
  const showInstall = t >= 0.653;
  const focus = t < 0.36 ? 0 : t < 0.46 ? 1 : 2;
  const instruction = t < 0.81 ? 0 : t < 0.90 ? 1 : t < 0.95 ? 2 : 3;
  return (
    <AbsoluteFill>
      <Caption index={3} kicker="Embedding models" lines={['Choose how', {text: 'you retrieve.', accent: true}]}
        sub="The embedding model maps each indexed passage to a vector for similarity search." width={545} size={68} />
      <section aria-label={showInstall ? 'Add an external embedding model' : 'Embedding model comparison'}
        style={{...board, color: C.text, opacity: enter * (showInstall ? turn : 1 - turn),
          transform: `translateY(${(1 - enter) * 32 + (showInstall ? 1 - turn : -turn) * 18}px)`}}>
        <div style={{color: C.accent, font: `500 24px ${FONT.mono}`, marginBottom: 12}}>Models &amp; Embeddings · Models</div>
        <h2 style={{font: `600 45px/1.1 ${FONT.display}`, letterSpacing: '-0.035em', margin: '0 0 32px'}}>
          {showInstall ? 'Add a model from Hugging Face' : 'Which model fits the source?'}
        </h2>
        {showInstall ? install.map(([label, detail], i) => (
          <div key={label} style={{display: 'grid', gridTemplateColumns: '58px 1fr', gap: 18, alignItems: 'center',
            minHeight: 109, borderTop: `1px solid ${C.borderStrong}`}}>
            <span style={{font: `500 26px ${FONT.mono}`, color: i === instruction ? C.accent : C.muted}}>{i + 1}</span>
            <div>
              <strong style={{fontSize: 30, color: i === instruction ? C.accent : C.textStrong}}>{label}</strong>
              <div style={{fontSize: 23, color: C.text2, marginTop: 5}}>{detail}</div>
            </div>
          </div>
        )) : (
          <div role="table" aria-label="Embedding catalog choices">
            <div role="row" style={{display: 'grid', gridTemplateColumns: columns, alignItems: 'end', gap: 16, padding: '0 18px 12px',
              font: `500 19px ${FONT.ui}`, color: C.text2}}>
              {['Model', 'Choose it for', 'Vector dims', 'Input tokens'].map(h => <span role="columnheader" key={h}>{h}</span>)}
            </div>
            {choices.map(({model, use, vector, limit}, i) => (
              <div key={model} role="row" style={{display: 'grid', gridTemplateColumns: columns, gap: 16, padding: '0 18px',
                alignItems: 'center', height: 84, borderTop: `1px solid ${C.borderStrong}`,
                borderLeft: `3px solid ${focus === i ? C.accent : 'transparent'}`, background: focus === i ? C.accentSoft : C.surface}}>
                <strong role="cell" style={{fontSize: 25, color: focus === i ? C.accent : C.textStrong}}>{model}</strong>
                <span role="cell" style={{fontSize: 23, color: C.text2}}>{use}</span>
                <span role="cell" style={{font: `500 23px ${FONT.mono}`, color: C.accent2Text}}>{vector}</span>
                <span role="cell" style={{font: `500 23px ${FONT.mono}`}}>{limit}</span>
              </div>
            ))}
          </div>
        )}
      </section>
    </AbsoluteFill>
  );
};
