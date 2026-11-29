import React from 'react';
import {AbsoluteFill} from 'remotion';
import {progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

// This example is the pinned GGUF in ChatModelCatalog. The live RAM estimate
// depends on the selected context length, so the guide gives the file size only.
const steps = [
  ['Find a model on Hugging Face', 'Search Qwen3 8B or paste the repository link.'],
  ['Files and details', 'Compare quantizations and the estimated RAM for each file.'],
  ['Download', 'Review the license, then select Accept and download.'],
];

export const ChatLibrary: React.FC<{duration: number}> = ({duration}) => {
  const t = useSceneFrame() / duration;
  const enter = progress(t, 0.012, 0.12);
  const step = t < 0.49 ? 0 : t < 0.76 ? 1 : 2;
  return (
    <AbsoluteFill>
      <Caption index={6} kicker="Chat models" lines={['Choose what', {text: 'answers.', accent: true}]}
        sub="A local chat model writes an answer from the passages your index retrieves." width={545} size={68} />
      <section aria-label="Download a larger GGUF model" style={{position: 'absolute', left: 693, top: 179,
        width: 1115, color: C.text, fontFamily: FONT.ui, opacity: enter, transform: `translateY(${(1 - enter) * 35}px)`}}>
        <div style={{font: `500 24px ${FONT.mono}`, color: C.accent, marginBottom: 12}}>Local AI models · Add from Hugging Face</div>
        <h2 style={{font: `600 45px/1.1 ${FONT.display}`, letterSpacing: '-0.035em', margin: '0 0 26px'}}>Download a larger chat model</h2>
        <div style={{padding: '22px 28px', borderLeft: `3px solid ${C.accent2}`, background: C.accent2Soft}}>
          <div style={{color: C.text2, fontSize: 21}}>Example file from Qwen/Qwen3-8B-GGUF</div>
          <div style={{color: C.accent2Text, font: `500 32px ${FONT.mono}`, margin: '7px 0'}}>Qwen3-8B-Q4_K_M.gguf</div>
          <div style={{color: C.text2, fontSize: 22}}>4.68 GiB download · runtime memory also depends on context length</div>
        </div>
        {steps.map(([label, detail], i) => (
          <div key={label} style={{display: 'grid', gridTemplateColumns: '48px 1fr', gap: 15, alignItems: 'center',
            minHeight: 102, borderBottom: `1px solid ${C.borderStrong}`}}>
            <span style={{font: `500 24px ${FONT.mono}`, color: i === step ? C.accent : C.muted}}>{i + 1}</span>
            <div>
              <strong style={{fontSize: 28, color: i === step ? C.accent : C.textStrong}}>{label}</strong>
              <div style={{fontSize: 23, color: C.text2, marginTop: 4}}>{detail}</div>
            </div>
          </div>
        ))}
        <p style={{margin: '19px 0 0', color: C.text2, fontSize: 22}}>The following GPU recording uses IBM Granite 3.3 2B.</p>
      </section>
    </AbsoluteFill>
  );
};
