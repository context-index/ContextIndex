// Renders still frames of the tutorial with one bundle: node scripts/stills.mjs <out-dir> <frame>[:name] ...
import {bundle} from '@remotion/bundler';
import {renderStill, selectComposition} from '@remotion/renderer';
import {mkdirSync} from 'node:fs';
import path from 'node:path';

const [outDir = 'out/stills', ...args] = process.argv.slice(2);
mkdirSync(outDir, {recursive: true});
const serveUrl = await bundle({entryPoint: path.resolve('src/index.ts'), publicDir: path.resolve('public/tutorial-load-chat-model')});
const browserExecutable = process.env.REMOTION_BROWSER ?? null;
const composition = await selectComposition({serveUrl, id: 'TutorialLoadChatModel', browserExecutable});
for (const a of args) {
  const [fr, name] = a.split(':');
  const frame = Number(fr);
  await renderStill({composition, serveUrl, output: path.join(outDir, `${name ?? 'f' + String(frame).padStart(4, '0')}.png`), frame, imageFormat: 'png', browserExecutable});
  console.log(`${name ?? frame}: frame ${frame}`);
}
