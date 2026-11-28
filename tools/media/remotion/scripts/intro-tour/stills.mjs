// Renders key still frames of the intro tour as PNG to out/intro-tour/stills (review without a full render): per scene one frame in
// the middle and one late in the scene (when its choreography has finished), from src/compositions/intro-tour/timeline.json.
//   node scripts/intro-tour/stills.mjs [scene id ...]
import {execFileSync} from 'node:child_process';
import {mkdirSync, readFileSync, writeFileSync} from 'node:fs';

const timeline = JSON.parse(readFileSync('src/compositions/intro-tour/timeline.json', 'utf8'));
const wanted = process.argv.slice(2);
const stills = [];
timeline.scenes.forEach((s, i) => {
  if (wanted.length && !wanted.includes(s.id)) return;
  const last = i === timeline.scenes.length - 1;
  const late = last ? timeline.totalFrames - 30 : s.from + s.duration - timeline.overlap - 12;
  stills.push([s.from + Math.round(s.duration * 0.45), `${String(i + 1).padStart(2, '0')}-${s.id}-mid`]);
  stills.push([late, `${String(i + 1).padStart(2, '0')}-${s.id}-late`]);
});

mkdirSync('out/intro-tour/stills', {recursive: true});
writeFileSync('out/intro-tour/props.json', JSON.stringify({voice: false}));
for (const [frame, name] of stills) {
  console.log(`${name}: frame ${frame}`);
  execFileSync('npx', ['remotion', 'still', 'src/index.ts', 'IntroTour', `out/intro-tour/stills/${name}.png`, `--frame=${frame}`,
    '--public-dir=public/intro-tour', '--props=out/intro-tour/props.json', '--log=error'], {stdio: 'inherit', shell: true});
}
