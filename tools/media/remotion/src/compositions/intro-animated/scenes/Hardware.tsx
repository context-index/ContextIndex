import React from 'react';
import {interpolate, useCurrentFrame} from 'remotion';
import {easeCard, easeInOut, mix, progress} from '../../../shared/anim';
import {Mark} from '../../../shared/components/Brand';
import {IndexLines, Shimmer} from '../components/Motion';
import {useSceneFrame} from '../../../shared/components/Pace';
import {FrontCard, Kicker, ProductWindow, Ring, Stage, VIEW} from '../components/Stage';
import {Shot} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';

// B7 Model warm-up meter, as the chat shows it while a model loads (chat/warmup capture): one cell per layer of IBM Granite
// 3.3 2B (40), filled in load order; the layers that stay on the CPU first (violet, hatched), then the ones on the GPU (teal).
// The 27 / 13 split is the one on that capture.
const LAYERS = 40;
const ON_CPU = 13;
const ON_GPU = LAYERS - ON_CPU;
const T_FILL = 66;
const PER_LAYER = 1.1;
const T_LAYERS = T_FILL + LAYERS * PER_LAYER;
const T_LOADED = T_LAYERS + 14;

// The Detected GPUs card of the Hardware tab (capture pixels): NVIDIA GeForce RTX 5080 Laptop GPU and AMD Radeon 890M.
const GPUS = {left: 600, top: 758, right: 1724, bottom: 964};

const Check: React.FC<{size?: number}> = ({size = 20}) => (
  <svg width={size} height={size} viewBox="0 0 14 14" style={{flex: 'none'}}>
    <circle cx="7" cy="7" r="6.2" fill={C.accentSoft} stroke={C.accentSoftBorder} />
    <path d="M4.3 7.2l1.8 1.8 3.6-3.8" fill="none" stroke={C.accent} strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
  </svg>
);

const Pending: React.FC<{size?: number}> = ({size = 20}) => (
  <svg width={size} height={size} viewBox="0 0 14 14" style={{flex: 'none'}}>
    <circle cx="7" cy="7" r="5.6" fill="none" stroke={C.borderStrong} strokeWidth="1.4" strokeDasharray="2 2.4" />
  </svg>
);

const HATCH = `repeating-linear-gradient(135deg, ${C.accent2} 0 4px, rgba(167,139,250,0.55) 4px 8px)`;

const Meter: React.FC<{f: number; rf: number}> = ({f, rf}) => {
  const filled = Math.max(0, Math.min(LAYERS, Math.floor((f - T_FILL) / PER_LAYER) + 1));
  const pct = f >= T_LOADED ? 100 : Math.round((filled / LAYERS) * 92);
  const loaded = f >= T_LOADED;
  const layersDone = filled >= LAYERS;
  const steps: {label: string; state: 'done' | 'now' | 'todo'}[] = [
    {label: 'Load the layers onto the GPU', state: layersDone ? 'done' : 'now'},
    {label: 'Prepare the context', state: loaded ? 'done' : layersDone ? 'now' : 'todo'},
    {label: 'Test the GPU', state: loaded ? 'done' : 'todo'},
  ];
  return (
    <div style={{display: 'grid', gap: 18}}>
      <div style={{display: 'flex', alignItems: 'center', gap: 16}}>
        <div style={{width: 48, height: 48, borderRadius: 12, background: C.surface2, border: `1px solid ${C.border}`, display: 'grid', placeItems: 'center'}}>
          <Mark size={36} sparkle />
        </div>
        <div>
          <div style={{font: `600 24px ${FONT.ui}`, color: C.textStrong}}>IBM Granite 3.3 2B Instruct</div>
          <div style={{font: `400 17px ${FONT.mono}`, color: C.muted, marginTop: 2}}>Q4_K_M · llama.cpp Vulkan · local</div>
        </div>
        <span
          style={{
            marginLeft: 'auto',
            display: 'flex',
            alignItems: 'center',
            gap: 8,
            font: `600 17px ${FONT.ui}`,
            padding: '5px 14px',
            borderRadius: 999,
            color: C.accent,
            background: C.accentSoft,
            border: `1px solid ${C.accentSoftBorder}`,
          }}
        >
          {loaded ? <Check size={16} /> : null}
          {loaded ? 'Loaded' : 'Loading'}
        </span>
      </div>
      <div style={{display: 'flex', alignItems: 'baseline', gap: 16}}>
        <span style={{font: `650 22px ${FONT.ui}`, color: C.text, fontVariantNumeric: 'tabular-nums', minWidth: 62}}>{pct} %</span>
        <span style={{font: `400 19px ${FONT.ui}`, color: C.text2}}>
          {loaded ? `${ON_GPU} layers on the GPU, ${ON_CPU} on the CPU` : 'Loading the weights onto the GPU'}
        </span>
      </div>
      <div style={{display: 'grid', gridTemplateColumns: `repeat(${LAYERS / 2}, 1fr)`, gap: 6}}>
        {Array.from({length: LAYERS}, (_, i) => {
          const at = T_FILL + i * PER_LAYER;
          const cpu = i < ON_CPU;
          const on = f >= at;
          const flash = interpolate(f - at, [0, 2, 8], [0, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
          const col = cpu ? C.accent2 : C.accent;
          return (
            <i
              key={i}
              style={{
                display: 'block',
                height: 22,
                borderRadius: 5,
                background: on ? (cpu ? HATCH : C.accent) : C.track,
                boxShadow: flash > 0 ? `0 0 0 ${3 * flash}px ${cpu ? 'rgba(167,139,250,0.35)' : 'rgba(94,234,212,0.35)'}, 0 0 ${16 * flash}px ${col}` : undefined,
              }}
            />
          );
        })}
      </div>
      <div style={{display: 'flex', alignItems: 'center', gap: 26, font: `400 18px ${FONT.ui}`, color: C.text2}}>
        <span style={{display: 'flex', alignItems: 'center', gap: 8}}>
          <i style={{width: 12, height: 12, borderRadius: 3, background: C.accent}} />
          GPU · {ON_GPU} layers
        </span>
        <span style={{display: 'flex', alignItems: 'center', gap: 8}}>
          <i style={{width: 12, height: 12, borderRadius: 3, background: HATCH}} />
          CPU · {ON_CPU} layers
        </span>
      </div>
      <div style={{display: 'grid', gap: 10, paddingTop: 4, borderTop: `1px solid ${C.border}`}}>
        {steps.map((s) => (
          <div key={s.label} style={{display: 'flex', alignItems: 'center', gap: 12, font: `400 19px ${FONT.ui}`, color: s.state === 'todo' ? C.muted : C.text2, marginTop: 6}}>
            {s.state === 'done' ? <Check /> : s.state === 'now' ? <IndexLines frame={rf} width={20} /> : <Pending />}
            {s.state === 'now' ? <Shimmer frame={rf} text={s.label} size={19} weight={500} /> : <span>{s.label}</span>}
          </div>
        ))}
      </div>
    </div>
  );
};

/** The Hardware tab of Models & Embeddings (both detected GPUs, Automatic); then the B7 warm-up meter of a chat model. */
export const Hardware: React.FC<{duration: number}> = ({duration}) => {
  const f = useSceneFrame();
  const rf = useCurrentFrame();
  const enter = progress(f, 0, 26);
  const drift = progress(f, 0, duration, (x) => x);
  const push = progress(f, 8, 44, easeInOut);
  const ring = progress(f, 30, 12);
  const card = progress(f, 52, 22, easeCard);
  const cam = {x: mix(0, 505, push), y: mix(0, 540, push), zoom: mix(1, 1.28, push)};
  return (
    <Stage>
      <ProductWindow url="localhost/admin/models" enter={enter} drift={drift} back={card * 0.6} from="left">
        <Shot src="shots/hardware.webp" w={2400} h={1900} viewW={VIEW.w} viewH={VIEW.h} cam={cam}>
          <Ring box={GPUS} p={ring} radius={26} />
        </Shot>
      </ProductWindow>
      <FrontCard p={card} drift={drift} style={{left: 510, top: 486, width: 900, padding: '28px 32px 26px'}}>
        <Meter f={f} rf={rf} />
      </FrontCard>
      <Kicker index={8} label="Hardware" />
    </Stage>
  );
};
