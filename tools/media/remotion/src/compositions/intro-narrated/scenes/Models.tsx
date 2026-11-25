import React from 'react';
import {AbsoluteFill, interpolate, useCurrentFrame} from 'remotion';
import {easeCard, mix, progress} from '../../../shared/anim';
import {Mark} from '../../../shared/components/Brand';
import {Caption, Reveal} from '../../../shared/components/Caption';
import {IndexLines, Shimmer} from '../components/Motion';
import {Shot, TITLE_BAR, Window} from '../../../shared/components/Window';
import {useSceneFrame} from '../../../shared/components/Pace';
import {C, FONT} from '../../../shared/theme';

// B7 Model warm-up meter: one cell per transformer layer, filled in load order, teal on the GPU and violet on the CPU.
// An example placement on mixed hardware (the meter works with any GPU, or none: then every cell is violet).
const LAYERS = 40;
const ON_GPU = 32;
const T_FILL = 10;
const PER_LAYER = 1.2;
const T_LOADED = T_FILL + LAYERS * PER_LAYER + 6;

// Real MCP tool names of the ContextIndex MCP server (src/ContextIndex.Mcp/KnowledgeTools.cs).
const MCP_TOOLS = ['search_knowledge', 'find_entities', 'analyze_impact'];

const Check: React.FC<{size?: number}> = ({size = 20}) => (
  <svg width={size} height={size} viewBox="0 0 14 14" style={{flex: 'none'}}>
    <circle cx="7" cy="7" r="6.2" fill={C.accentSoft} stroke={C.accentSoftBorder} />
    <path d="M4.3 7.2l1.8 1.8 3.6-3.8" fill="none" stroke={C.accent} strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
  </svg>
);

const Ring: React.FC<{size?: number}> = ({size = 20}) => (
  <svg width={size} height={size} viewBox="0 0 14 14" style={{flex: 'none'}}>
    <circle cx="7" cy="7" r="5.6" fill="none" stroke={C.borderStrong} strokeWidth="1.4" strokeDasharray="2 2.4" />
  </svg>
);

const Meter: React.FC<{f: number; rf: number}> = ({f, rf}) => {
  const filled = Math.max(0, Math.min(LAYERS, Math.floor((f - T_FILL) / PER_LAYER) + 1));
  const pct = Math.round((filled / LAYERS) * 100);
  const loaded = f >= T_LOADED;
  const layersDone = filled >= LAYERS;
  const steps: {label: string; state: 'done' | 'now' | 'todo'}[] = [
    {label: 'Read the model file', state: 'done'},
    {label: 'Load the layers onto the GPU and CPU', state: layersDone ? 'done' : 'now'},
    {label: 'Warm-up run', state: loaded ? 'done' : layersDone ? 'now' : 'todo'},
  ];
  return (
    <div style={{display: 'grid', gap: 18}}>
      <div style={{display: 'flex', alignItems: 'center', gap: 16}}>
        <div style={{width: 48, height: 48, borderRadius: 12, background: C.surface2, border: `1px solid ${C.border}`, display: 'grid', placeItems: 'center'}}>
          <Mark size={36} sparkle />
        </div>
        <div>
          <div style={{font: `600 24px ${FONT.ui}`, color: C.textStrong}}>IBM Granite 3.3 2B Instruct</div>
          <div style={{font: `400 17px ${FONT.mono}`, color: C.muted, marginTop: 2}}>Q4_K_M · 1.5 GB · local</div>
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
      <div style={{display: 'grid', gridTemplateColumns: `repeat(${LAYERS / 2}, 1fr)`, gap: 6}}>
        {Array.from({length: LAYERS}, (_, i) => {
          const at = T_FILL + i * PER_LAYER;
          const cpu = i >= ON_GPU;
          const col = cpu ? C.accent2 : C.accent;
          const on = f >= at;
          const flash = interpolate(f - at, [0, 2, 8], [0, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
          return (
            <i
              key={i}
              style={{
                display: 'block',
                height: 22,
                borderRadius: 5,
                background: on ? col : C.track,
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
          <i style={{width: 12, height: 12, borderRadius: 3, background: C.accent2}} />
          CPU · {LAYERS - ON_GPU} layers
        </span>
        <span style={{marginLeft: 'auto', font: `650 22px ${FONT.ui}`, color: C.text, fontVariantNumeric: 'tabular-nums'}}>{pct} %</span>
      </div>
      <div style={{display: 'grid', gap: 10, paddingTop: 4, borderTop: `1px solid ${C.border}`}}>
        {steps.map((s) => (
          <div key={s.label} style={{display: 'flex', alignItems: 'center', gap: 12, font: `400 19px ${FONT.ui}`, color: s.state === 'todo' ? C.muted : C.text2, marginTop: 6}}>
            {s.state === 'done' ? <Check /> : s.state === 'now' ? <IndexLines frame={rf} width={20} /> : <Ring />}
            {s.state === 'now' ? <Shimmer frame={rf} text={s.label} size={19} weight={500} /> : <span>{s.label}</span>}
          </div>
        ))}
      </div>
    </div>
  );
};

/**
 * The Local AI models page and the B7 warm-up meter; then the MCP line. `mcpAt` is the scene frame (paced) at which the MCP
 * line appears: the narration's MCP sentence.
 */
export const Models: React.FC<{duration: number; mcpAt?: number}> = ({duration, mcpAt = 56}) => {
  const f = useSceneFrame();
  const rf = useCurrentFrame();
  const enter = progress(f, 0, 26);
  const card = progress(f, 2, 22, easeCard);
  const drift = progress(f, 0, duration, (x) => x);

  const W = 1040;
  const H = 760;
  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Window
        width={W}
        height={H}
        url="localhost/admin/ai-models"
        glow={enter * 0.6}
        style={{
          left: 820,
          top: 60,
          opacity: 0.7 * enter,
          transform: `translateX(${(1 - enter) * 260 - drift * 30}px) translateZ(-200px) rotateY(${mix(-22, -14, enter)}deg) rotateX(5deg)`,
          transformOrigin: '0% 50%',
        }}
      >
        <Shot src="shots/models.webp" w={2400} h={2362} viewW={W} viewH={H - TITLE_BAR} cam={{x: 460, y: 360 + drift * 120, zoom: 1.3}} />
      </Window>

      <div
        style={{
          position: 'absolute',
          left: 860,
          top: 430,
          width: 900,
          padding: '28px 32px 26px',
          borderRadius: 24,
          background: 'rgba(15,18,24,0.97)',
          border: `1px solid ${C.borderStrong}`,
          boxShadow: '0 60px 140px rgba(0,0,0,0.7), 0 0 90px rgba(94,234,212,0.08)',
          opacity: card,
          transform: `translateY(${(1 - card) * 60 - drift * 12}px) scale(${0.95 + 0.05 * card})`,
          filter: card < 1 ? `blur(${(1 - card) * 8}px)` : undefined,
        }}
      >
        <Meter f={f} rf={rf} />
      </div>

      <Caption
        index={4}
        kicker="Local AI"
        lines={['Local AI on your', {text: 'GPU or CPU.', accent: true}]}
        sub="Layers go where your hardware has room."
        start={6}
        width={680}
      >
        <Reveal at={mcpAt} style={{marginTop: 40}}>
          <div
            style={{
              display: 'inline-flex',
              flexDirection: 'column',
              gap: 10,
              padding: '18px 24px',
              borderRadius: 18,
              background: 'rgba(15,18,24,0.9)',
              border: `1px solid ${C.accent2Border}`,
              boxShadow: '0 0 60px rgba(167,139,250,0.12)',
            }}
          >
            <div style={{display: 'flex', alignItems: 'center', gap: 14, font: `600 26px ${FONT.ui}`, color: C.textStrong}}>
              <svg width="28" height="28" viewBox="0 0 24 24" fill="none" stroke={C.accent2} strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                <path d="M9 2v6M15 2v6M6 8h12v3a6 6 0 0 1-12 0V8ZM12 17v5" />
              </svg>
              Works with your coding agent (MCP)
            </div>
            <div style={{font: `400 17px ${FONT.mono}`, color: C.muted, paddingLeft: 42}}>{MCP_TOOLS.join(' · ')} · …</div>
          </div>
        </Reveal>
      </Caption>
    </AbsoluteFill>
  );
};
