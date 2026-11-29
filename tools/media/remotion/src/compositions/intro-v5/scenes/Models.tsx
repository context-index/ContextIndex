import React from 'react';
import {AbsoluteFill, Img, staticFile} from 'remotion';
import {easeCard, easeInOut, mix, progress} from '../../../shared/anim';
import {Mark} from '../../../shared/components/Brand';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Window} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';

const plates = {
  status: {file: 'runtime-status.png', width: 2400},
  idle: {file: 'runtime-idle.png', width: 1692},
  loading: {file: 'ai-models-loading.webp', width: 1692},
};

// These are apertures onto unmodified Dark Mode captures. The other models and the old readings never enter the picture.
const Detail: React.FC<{
  plate: keyof typeof plates;
  box: readonly [number, number, number, number];
  scale?: number;
}> = ({plate, box: [x, y, width, height], scale = 1}) => (
  <div style={{position: 'relative', flex: 'none', width: width * scale, height: height * scale, overflow: 'hidden'}}>
    <Img src={staticFile(`shots/${plates[plate].file}`)} alt="" style={{
      position: 'absolute', maxWidth: 'none', width: plates[plate].width * scale, left: -x * scale, top: -y * scale,
    }} />
  </div>
);

const phases = {
  reading: 'Reading the model file',
  offloading: 'Loading the weights onto the GPU',
  'self-test': 'Testing the GPU (first load only)',
  'creating-context': 'Preparing the context',
  ready: 'Ready',
};

// The single-GPU first load in LlamaCppChatBackend.TryGpuAsync tests the device before LoadCoreAsync completes placement.
// ModelLoadProgressTests asserts that order. ModelLoadTracker holds the largest percentage seen across phase changes.
function loadAt(t: number): {phase: keyof typeof phases; percent: number} {
  if (t < 0.245) return {phase: 'reading', percent: 0};
  if (t < 0.445) return {phase: 'offloading', percent: Math.floor(50 * progress(t, 0.245, 0.19, easeInOut))};
  if (t < 0.565) return {phase: 'self-test', percent: 55 + Math.floor(44 * progress(t, 0.445, 0.118, easeInOut))};
  if (t < 0.62) return {phase: 'creating-context', percent: 99};
  return {phase: 'ready', percent: 100};
}

const info = '#85B5FF';
const transformerLayers = 40;

const WarmupRow: React.FC<{load: ReturnType<typeof loadAt>}> = ({load}) => {
  // ModelLoadProgressBar.Row uses B8 plus B7's compact row after placement is known.
  // Its 40 transformer cells exclude the output layer included in llama.cpp's final 41/41 device reading.
  const filled = Math.min(transformerLayers, Math.floor(load.percent / 50 * transformerLayers));
  const fraction = load.percent / 100;
  return (
    <div data-testid="runtime-load-progress" data-phase={load.phase} data-percent={load.percent}
      style={{display: 'grid', gap: 10, paddingTop: 3}}>
      <div data-testid="runtime-load-progress-bar" role="progressbar" aria-label={phases[load.phase]}
        aria-valuemin={0} aria-valuemax={100} aria-valuenow={load.percent}
        style={{display: 'flex', alignItems: 'center', gap: 14, color: C.text2, fontSize: 24}}>
        <div style={{position: 'relative', width: 32, height: 32}}>
          <Mark size={32} style={{opacity: 0.19, position: 'absolute'}} />
          <Mark size={32} parts={{frame: fraction, lines: [fraction > 1 / 3 ? 1 : 0, fraction > 2 / 3 ? 1 : 0, 0], dot: 0}}
            style={{position: 'absolute'}} />
        </div>
        <strong style={{minWidth: 76, color: C.text, fontVariantNumeric: 'tabular-nums'}}>{load.percent} %</strong>
        <span data-testid="runtime-load-progress-phase">{phases[load.phase]}</span>
        {load.phase === 'creating-context' && <span style={{fontSize: 17, padding: '2px 9px', border: `1px dashed ${C.borderStrong}`, borderRadius: 16}}>estimated</span>}
      </div>
      <div data-testid="runtime-load-progress-layers" data-filled={filled} style={{
        height: 9, display: 'grid', gridTemplateColumns: `repeat(${transformerLayers}, 1fr)`, gap: 2,
        visibility: load.phase === 'reading' ? 'hidden' : 'visible',
      }}>
        {Array.from({length: transformerLayers}, (_, i) => <i key={i} style={{
          borderRadius: 2, background: i < filled ? C.accent : C.track,
          boxShadow: i === filled - 1 && filled < transformerLayers ? '0 0 9px rgba(94,234,212,.54)' : undefined,
        }} />)}
      </div>
    </div>
  );
};

const labelStyle: React.CSSProperties = {fontSize: 20, color: C.muted, marginBottom: 4};
const valueStyle: React.CSSProperties = {fontSize: 24, color: C.text, margin: 0, fontVariantNumeric: 'tabular-nums'};

// The native totals tile is separate from the model. For this one-model recording GetStatus sums just Granite's 750 MB RAM.
const Reservation: React.FC = () => (
  <div data-testid="runtime-memory" style={{background: C.surface2, border: `1px solid ${C.borderSubtle}`,
    borderRadius: 12, padding: '12px 17px', width: 398, boxSizing: 'border-box'}}>
    <Detail plate="status" box={[1480, 1630, 322, 32]} scale={0.83} />
    <div style={{height: 7, background: C.track, borderRadius: 6, margin: '6px 0'}}>
      <div style={{height: '100%', width: `${750 / (23.3 * 1024) * 100}%`, background: C.accent, borderRadius: 6}} />
    </div>
    <div style={{fontSize: 21, color: C.text2}}>750.0 MB reserved of 23.3 GB</div>
    <div style={{fontSize: 19, color: C.muted}}>budget of 31.1 GB memory</div>
  </div>
);

export const Models: React.FC<{duration: number}> = ({duration}) => {
  const t = useSceneFrame() / duration;
  const enter = progress(t, 0.006, 0.095, easeCard);
  const push = progress(t, 0.15, 0.15, easeInOut) * (1 - progress(t, 0.52, 0.17, easeInOut));
  const settle = progress(t, 0.54, 0.18, easeInOut);
  const reveal = progress(t, 0.58, 0.11, easeInOut);
  const load = loadAt(t);
  const loaded = load.phase === 'ready';
  const generating = t >= 0.738;
  const sampled = t >= 0.785;
  const cardState = generating ? 'generating' : loaded ? 'ready' : 'loading';
  const glow = progress(t, 0.62, 0.027) * (1 - progress(t, 0.655, 0.055));
  const speedFocus = progress(t, 0.785, 0.048, easeInOut) * (1 - 0.7 * progress(t, 0.88, 0.07));
  const stateLabel = generating ? 'Generating · busy: 1 chat' : loaded ? 'Loaded · idle' : 'Loading';
  return (
    <AbsoluteFill data-runtime-scene style={{perspective: 2300}}>
      <Caption index={7} kicker="Local AI models" lines={['Run local chat', {text: 'on your GPU.', accent: true}]}
        sub="Follow the model from disk to its first answer." start={6} width={546} size={64} />
      <Window width={1106} height={866} url="localhost/admin/ai-models" glow={0.68 + glow * 0.3}
        style={{left: 690, top: 108, opacity: enter, transformOrigin: '45% 50%',
          transform: `translate3d(${42 * (1 - enter) - 12 * t}px,${24 * (1 - enter)}px,${mix(-145, -25, enter) + 20 * push}px)
            rotateY(${mix(-14, -5, enter) + 3 * settle}deg) rotateX(${mix(4, 2, enter) - 1.5 * settle}deg) scale(${1 + 0.025 * push})`}}>
        <div data-runtime-content style={{padding: '20px 34px', color: C.text, fontFamily: FONT.ui, fontVariantNumeric: 'tabular-nums'}}>
          <Detail plate="status" box={[552, 197, 535, 81]} scale={0.68} />
          <div style={{display: 'flex', alignItems: 'center', justifyContent: 'space-between', height: 85,
            padding: '0 16px', background: C.surface, border: `1px solid ${C.border}`, borderRadius: 14, margin: '10px 0 15px'}}>
            <Detail plate="status" box={[595, 1007, 600, 80]} scale={0.94} />
            <Detail plate="status" box={[1744, 669, 500, 88]} scale={0.82} />
          </div>
          <section data-testid="runtime-panel">
            <div style={{height: mix(43, 106, reveal), display: 'flex', alignItems: 'center', justifyContent: 'space-between', marginBottom: 10}}>
              <h3 style={{margin: 0, fontSize: 26, color: C.textStrong}}>Loaded models</h3>
              {loaded && <div data-testid="runtime-totals" style={{opacity: reveal}}><Reservation /></div>}
            </div>
            <div data-testid="runtime-model" data-state={cardState} data-model="local:granite-3.3-2b-instruct-q4km" style={{
              border: `1px solid ${C.borderStrong}`, borderLeft: `5px ${loaded ? 'solid' : 'dashed'} ${cardState === 'ready' ? C.accent : info}`,
              background: C.surface, borderRadius: 16, padding: '18px 24px 20px', boxShadow: `0 0 ${38 * glow}px rgba(94,234,212,${0.26 * glow})`,
            }}>
              <Detail plate="loading" box={[30, 18, 565, 80]} scale={0.87} />
              <div style={{display: 'flex', alignItems: 'center', gap: 13, height: 35, margin: '4px 0 10px'}}>
                <span data-testid="model-state-chip" style={{display: 'inline-flex', alignItems: 'center', gap: 8, color: cardState === 'ready' ? C.accent : info, fontSize: 23, fontWeight: 600}}>
                  {cardState === 'ready' ? '✓' : <Mark size={25} />} {stateLabel}
                </span>
                <Detail plate="loading" box={[1546, 22, 123, 47]} scale={0.69} />
                <span style={{border: `1px solid ${C.borderStrong}`, borderRadius: 20, color: C.text2, padding: '3px 11px', fontSize: 18}}>Pinned: RTX 5080</span>
              </div>
              <div data-testid="runtime-activity" style={{height: 58, display: 'grid', alignItems: 'center', marginBottom: 8}}>
                {loaded ? <div data-testid="runtime-slots" style={{display: 'flex', gap: 5}}>
                  {[0, 1].map(slot => <i key={slot} style={{width: 31, height: 10, borderRadius: 6, border: `1px solid ${C.borderStrong}`,
                    background: generating && slot === 0 ? info : C.surface3}} />)}
                </div> : <WarmupRow load={load} />}
              </div>
              <div style={{borderTop: `1px solid ${C.border}`, paddingTop: 11}}>
                <dl style={{display: 'grid', gridTemplateColumns: '39% 1fr', gap: '12px 12px', margin: 0}}>
                  <div><dt style={labelStyle}>Chats</dt><dd data-testid="runtime-chats" style={valueStyle}>{generating ? 1 : 0} of 2 running · 0 waiting</dd></div>
                  <div style={{position: 'relative'}}><dt style={labelStyle}>Tokens per second</dt>
                    <dd data-testid="runtime-speed" style={valueStyle}>{sampled ? 'now 94.2 · last –' : 'now – · last –'}</dd>
                    <i aria-hidden style={{position: 'absolute', inset: '-6px auto -5px -10px', width: 238, border: `2px solid ${C.accent}`,
                      borderRadius: 10, boxShadow: '0 0 20px rgba(94,234,212,.24)', opacity: speedFocus}} />
                  </div>
                  <div style={{gridColumn: '1 / -1'}}><dt style={{marginLeft: -3}}><Detail plate="idle" box={[33, 824, 94, 31]} scale={0.92} /></dt>
                    <dd data-testid="runtime-device" style={valueStyle}>{loaded ? 'NVIDIA GeForce RTX 5080 Laptop GPU · 41/41 layers · pinned' : '–'}</dd></div>
                  <div style={{gridColumn: '1 / -1'}}><dt style={{marginLeft: -3}}><Detail plate="idle" box={[33, 908, 111, 31]} scale={0.92} /></dt>
                    <dd data-testid="runtime-memory-model" style={valueStyle}>{loaded ? 'RAM ≈ 750.0 MB · VRAM 2.2 GB (measured)' : 'RAM ≈ 750.0 MB · VRAM ≈ 3.1 GB'}</dd></div>
                </dl>
              </div>
              <div data-runtime-actions={cardState} style={{display: 'flex', gap: 12, marginTop: 15}}>
                {(generating ? ['Eject when done', 'Stop and eject'] : loaded ? ['Eject', 'Reload'] : ['Cancel loading']).map(label => (
                  <span key={label} style={{border: `1px solid ${C.borderStrong}`, borderRadius: 7, padding: '5px 12px',
                    fontSize: 18, color: label === 'Cancel loading' || label === 'Stop and eject' ? '#FCA5A5' : C.text2}}>{label}</span>
                ))}
              </div>
            </div>
          </section>
        </div>
      </Window>
    </AbsoluteFill>
  );
};
