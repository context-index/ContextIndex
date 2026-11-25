// Renders still frames of the intro as PNG with one bundle: node scripts/stills.mjs <out-dir> <frame>[:name] ...
// Without frames: one key frame per scene (late in the scene, when its animation has finished) from src/timeline.json.
import {bundle} from '@remotion/bundler';
import {renderStill, selectComposition} from '@remotion/renderer';
import {mkdirSync, readFileSync} from 'node:fs';
import path from 'node:path';

const [outDir = 'out/stills', ...args] = process.argv.slice(2);
const timeline = JSON.parse(readFileSync('src/compositions/intro-animated/timeline.json', 'utf8'));
const names = {
  opening: '01-opening', overview: '02-dashboard', indexing: '03-indexing', search: '04-search', graph: '05-knowledge-graph',
  impact: '06-impact', chat: '07-ai-chat', mcp: '08-mcp', hardware: '09-hardware', end: '10-end-card',
};
const frames = args.length
  ? args.map((a) => {
      const [fr, name] = a.split(':');
      return [Number(fr), name ?? `f${String(fr).padStart(4, '0')}`];
    })
  : timeline.scenes.map((s, i) => {
      const last = i === timeline.scenes.length - 1;
      return [last ? timeline.totalFrames - 40 : s.from + s.duration - timeline.overlap - 6, names[s.id]];
    });

mkdirSync(outDir, {recursive: true});
const serveUrl = await bundle({entryPoint: path.resolve('src/index.ts'), publicDir: path.resolve('public/intro-animated')});
const composition = await selectComposition({serveUrl, id: 'IntroAnimated', inputProps: {voice: false}});
for (const [frame, name] of frames) {
  await renderStill({composition, serveUrl, output: path.join(outDir, `${name}.png`), frame, inputProps: {voice: false}, imageFormat: 'png'});
  console.log(`${name}: frame ${frame}`);
}
