// Renders key still frames of the narrated intro as PNG to out/v2/stills (npm run stills): one per scene, taken late in the
// scene when its animation has finished, plus one frame of the captioned variant. Frames come from src/timeline.json.
import {execFileSync} from 'node:child_process';
import {mkdirSync, readFileSync} from 'node:fs';

const timeline = JSON.parse(readFileSync('src/compositions/intro-narrated/timeline.json', 'utf8'));
const names = {opening: '01-opening-lockup', overview: '02-overview', search: '03-search-graph', chat: '04-chat-answer', models: '05-models-mcp', end: '06-end-card'};

const stills = timeline.scenes.map((s, i) => {
  const last = i === timeline.scenes.length - 1;
  const frame = last ? timeline.totalFrames - 2 : s.from + s.duration - timeline.overlap - 12;
  return ['IntroNarrated', frame, names[s.id]];
});
const search = timeline.scenes.find((s) => s.id === 'search');
// 1.5 s into the graph sentence, while its caption is fully visible.
stills.push(['IntroNarratedCaptions', search.from + search.beats[1] + 45, '07-captions-search']);

mkdirSync('out/v2/stills', {recursive: true});
for (const [comp, frame, name] of stills) {
  console.log(`${name}: ${comp} frame ${frame}`);
  execFileSync('npx', ['remotion', 'still', comp, `out/v2/stills/${name}.png`, `--frame=${frame}`, '--log=error'], {stdio: 'inherit', shell: true});
}
