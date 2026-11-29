import React from 'react';
import {AbsoluteFill} from 'remotion';
import {easeInOut, mix, progress} from '../../../shared/anim';
import {Caption} from '../../../shared/components/Caption';
import {useSceneFrame} from '../../../shared/components/Pace';
import {Window} from '../../../shared/components/Window';
import {C, FONT} from '../../../shared/theme';
import {GinCapture} from './GinCapture';

// StagesJson for Gin run dc158e1c-0430-4091-8bed-8a02f135785c, from the showcase database.
// Counts are interpolated between its recorded endpoints; these beat positions are editorial, not a clock.
const stages = [
  {id: 'scan', name: 'Scanning', unit: 'files', total: 121, weight: 0.02, start: 0, end: 0.215},
  {id: 'parse', name: 'Reading and parsing', unit: 'files', total: 121, weight: 0.20, start: 0.215, end: 0.42},
  {id: 'write', name: 'Writing documents', unit: 'documents', total: 121, weight: 0.10, start: 0.215, end: 0.42},
  {id: 'corpus', name: 'Code analysis', unit: 'analyzers', total: 3, weight: 0.06, start: 0.42, end: 0.53},
  {id: 'link', name: 'Linking (graph)', unit: 'references', total: 2371, weight: 0.04, start: 0.53, end: 0.677},
  {id: 'embed', name: 'Embedding', unit: 'texts', total: 1113, weight: 0.55, start: 0.427, end: 0.825},
  {id: 'vector', name: 'Vector index', unit: 'indexes', total: 0, weight: 0.03, start: 0.825, end: 0.825},
] as const;

// IndexProgressView.StageIcon, from the product's Icons.cs.
const icons = {
  scan: 'M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM20 20l-4-4',
  parse: 'M6 3h8l4 4v14H6zM14 3v4h4M9 13h6M9 17h4',
  write: 'M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3zM4 6v12c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3',
  corpus: 'M8 7l-5 5 5 5M16 7l5 5-5 5M13.5 5l-3 14',
  link: 'M5 5a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM19 5a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM12 15a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM6.5 8.5l4.5 6.5M17.5 8.5l-4.5 6.5M7 7h10',
  embed: 'M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8z',
  vector: 'M12 3l9 5-9 5-9-5zM3 13l9 5 9-5',
  file: 'M6 3h8l4 4v14H6zM14 3v4h4',
  check: 'M5 12l5 5 9-10',
};
const blue = '#8DBBFF';
type Stage = (typeof stages)[number];
type State = 'not started' | 'running' | 'done' | 'skipped';
type Reading = {state: State; done: number; total: number | null; fraction: number | null};
const format = new Intl.NumberFormat('en-US');
const pct = (fraction: number) => {
  const n = Math.round(fraction * 1000) / 10;
  return `${n > 0 && n < 10 && !Number.isInteger(n) ? n.toFixed(1) : Math.round(n)} %`;
};
const countAt = (time: number, start: number, end: number, total: number) =>
  Math.floor(total * progress(time, start, end - start, x => x));

function reading(stage: Stage, time: number): Reading {
  if (time < stage.start) return {state: 'not started', done: 0, total: null, fraction: 0};
  // The local SQLite store skips the PostgreSQL vector-index stage.
  if (stage.id === 'vector') return {state: 'skipped', done: 0, total: null, fraction: 0};
  if (time >= stage.end) return {state: 'done', done: stage.total, total: stage.total, fraction: 1};
  let done = countAt(time, stage.start, stage.end, stage.total);
  let total: number | null = stage.total;
  if (stage.id === 'scan') total = null; // Discovering files precedes knowing the total.
  if (stage.id === 'parse' || stage.id === 'write') {
    // FileDone and Write.Add are published together as document batches are committed.
    done = countAt(time, 0.272, stage.end, stage.total);
    if (stage.id === 'write') total = countAt(time, stage.start, 0.272, stage.total) || null;
  }
  if (stage.id === 'link') {
    // The linker finds mentions without a total, then resolves the known references.
    total = time < 0.56 ? null : stage.total;
    done = countAt(time, 0.56, stage.end, stage.total);
  }
  return {state: 'running', done, total, fraction: total ? done / total : null};
}

const Icon: React.FC<{name: keyof typeof icons; size?: number}> = ({name, size = 23}) => (
  <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8"
    strokeLinecap="round" strokeLinejoin="round" aria-hidden><path d={icons[name]} /></svg>
);

const Row: React.FC<{stage?: Stage; value: Reading; time: number}> = ({stage, value, time}) => {
  const active = value.state === 'running';
  const completed = value.state === 'done';
  const color = completed ? C.accent : active ? blue : C.muted;
  const counted = stage && (active || completed);
  const count = counted && (value.total !== null || stage.id === 'scan')
    ? `${format.format(value.done)}${value.total !== null ? ` / ${format.format(value.total)}` : ''} ${stage.unit}`
    : '';
  const uncertain = active && value.fraction === null;
  return (
    <div style={{height: stage ? 58 : 68, boxSizing: 'border-box', borderBottom: stage ? undefined : `1px solid ${C.border}`}}>
      <div style={{display: 'grid', gridTemplateColumns: '28px 289px 146px 1fr 82px', columnGap: 7, alignItems: 'center', height: 35}}>
        <div style={{display: 'flex', alignItems: 'center', justifyContent: 'center', color}}>
          {completed ? <Icon name="check" size={21} /> : value.state === 'skipped' ? '–' :
            <span style={{width: 9, height: 9, borderRadius: '50%', border: `2px solid ${color}`, background: active ? color : 'transparent'}} />}
        </div>
        <div style={{display: 'flex', alignItems: 'center', gap: 9, color: active || completed ? C.textStrong : C.muted, fontWeight: 600}}>
          {stage && <span style={{display: 'flex', color}}><Icon name={stage.id} /></span>}
          {stage?.name ?? 'Whole run'}
        </div>
        <span style={{color, fontSize: 19}}>{value.state}</span>
        <span style={{color: C.text2, fontSize: 20}}>{count || (active && stage?.id === 'link' && value.total === null ? 'finding mentions in the documents…' : '')}</span>
        <span style={{textAlign: 'right', color: C.text2, fontSize: 21}}>{(active || completed) && value.fraction !== null ? pct(value.fraction) : ''}</span>
      </div>
      <div style={{height: stage ? 6 : 8, borderRadius: 8, background: C.track, marginTop: 4, overflow: 'hidden'}}>
        <div style={uncertain
          ? {width: '100%', height: '100%', background: blue, opacity: 0.20 + 0.10 * Math.cos(time * Math.PI * 22)}
          : {width: `${(value.fraction ?? 0) * 100}%`, height: '100%', background: color, borderRadius: 8}} />
      </div>
    </div>
  );
};

export const Indexing: React.FC<{duration: number}> = ({duration}) => {
  const time = useSceneFrame() / duration;
  const enter = progress(time, 0.018, 0.09);
  const finish = time >= stages[6].start;
  const rows = stages.map(stage => reading(stage, time));
  const [scan, parsed, , , , embed] = rows;
  // IndexStageWeights.Of fallback for the illustrative live snapshots with no elapsed time/ETA.
  // A skipped stage contributes zero weight; it settles at the same instant as the outcome.
  const overall = finish ? 1 : rows.reduce((sum, row, i) => sum + stages[i].weight * (row.fraction ?? 0), 0);
  const currentStage = stages.find((_, i) => rows[i].state === 'running') ?? stages[5];
  const phase = {scan: 'Scanning', parse: 'Indexing files', write: 'Indexing files', corpus: 'Analyzing code',
    link: 'Linking', embed: 'Embedding', vector: 'Building vector index'}[currentStage.id];
  const settle = progress(time, 0.64, 0.14, easeInOut);
  const push = progress(time, 0.095, 0.12, easeInOut) * (1 - settle);

  return (
    <AbsoluteFill style={{perspective: 2400}}>
      <Window width={1108} height={806} url="localhost/indexing/runs/dc158e1c-0430-4091-8bed-8a02f135785c"
        glow={0.5 * enter} style={{left: 717, top: 142, opacity: enter, transformOrigin: '22% 50%',
          transform: `translateY(${(1 - enter) * 54}px) rotateY(${mix(-13, -3, enter) - push * 1.6}deg) rotateX(${mix(5, 1.5, enter)}deg)`}}>
        <div style={{position: 'absolute', inset: 0, font: `500 23px ${FONT.ui}`, color: C.text, fontVariantNumeric: 'tabular-nums',
          transformOrigin: '20% 36%', transform: `scale(${1 + push * 0.035})`}}>
          {/* The original title prefix survives the crop. The project-specific pixels and all worker rows are outside the slice. */}
          <GinCapture shot="indexing-run" box={[0, 14, 385, 72]} style={{left: 24, top: 15, transform: 'scale(0.76)', transformOrigin: '0 0'}} />
          <span style={{position: 'absolute', left: 322, top: 14, font: `600 45px/1.24 ${FONT.ui}`, color: C.textStrong}}>gin</span>
          <div style={{position: 'absolute', left: 22, right: 22, top: 81, bottom: 19, background: C.surface, border: `2px solid ${C.border}`,
            borderRadius: 20, padding: '20px 26px'}}>
            <div style={{position: 'relative', height: 51, fontSize: 29, color: C.textStrong, fontWeight: 650}}>
              {finish ? <GinCapture shot="indexing-run" box={[39, 225, 275, 43]} style={{left: -2, top: -3, transform: 'scale(0.94)', transformOrigin: '0 0'}} /> : 'Indexing now'}
            </div>
            <div style={{height: 43, display: 'flex', alignItems: 'center', gap: 12}}>
              <svg width="31" height="31" viewBox="0 0 64 64" fill="none" strokeLinecap="round" aria-hidden>
                <path stroke={C.track} strokeWidth="8" d="M46 12H24a12 12 0 0 0-12 12v16a12 12 0 0 0 12 12h22" />
                <path stroke={C.accent} strokeWidth="8" d="M46 12H24a12 12 0 0 0-12 12v16a12 12 0 0 0 12 12h22"
                  pathLength="1" strokeDasharray="1 1" strokeDashoffset={1 - overall} opacity={overall > 0 ? 1 : 0} />
                <path stroke={C.text} opacity={Math.min(1, Math.max(0.18, (overall * 100 - 63) / 4))} strokeWidth="7" d="M26 32h14" />
                <circle cx="50" cy="32" r={5.5 * Math.min(1, Math.max(0, (overall * 100 - 96) / 4))} fill={C.accent2} />
              </svg>
              <span style={{display: 'inline-flex', alignItems: 'center', gap: 7, fontSize: 22, padding: '3px 12px', borderRadius: 22,
                border: `1px solid ${finish ? 'transparent' : '#314f76'}`, background: finish ? undefined : '#111d2f', color: finish ? C.accent : blue}}>
                <Icon name={finish ? 'check' : currentStage.id} size={20} />{finish ? 'Succeeded' : phase}
              </span>
              <span style={{marginLeft: 'auto', color: C.text2}}>{pct(overall)}</span>
              {finish && <span style={{border: `1px solid ${C.borderStrong}`, borderRadius: 9, background: C.surface2, padding: '5px 14px', fontSize: 20}}>Details</span>}
            </div>
            <div style={{display: 'flex', alignItems: 'center', gap: 9, height: 51, color: C.text2, fontSize: 21}}>
              <Icon name="file" size={20} /><span>Files</span><span>{parsed.done} / {scan.state === 'done' ? stages[0].total : 0}</span>
              {embed.state !== 'not started' && <><span style={{display: 'flex', marginLeft: 40}}><Icon name="embed" size={21} /></span>
                <span>Embeddings</span><span>{format.format(embed.done)} / {format.format(stages[5].total)}</span></>}
            </div>
            <Row time={time} value={{state: finish ? 'done' : 'running', done: 0, total: null, fraction: overall}} />
            <div style={{marginTop: 8}}>
              {stages.map((stage, i) => <Row key={stage.id} stage={stage} value={rows[i]} time={time} />)}
            </div>
          </div>
        </div>
      </Window>
      <Caption index={1} kicker="Indexing" lines={['From files', {text: 'to an index.', accent: true}]}
        sub="Watch Gin’s files become searchable passages." width={550} size={72} />
    </AbsoluteFill>
  );
};
