// Records one scene of the real app: CDP screencast (lossless PNG frames with their timestamps), then a constant 30 fps clip.
// Usage: node rec.mjs <scene>   (scenes below; clips land in clips/<scene>.mp4, raw frames in frames/<scene>/)
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { launch, signIn, newPage, go, style, VW, VH, DSF } from './lib.mjs';

const W = Math.round(VW * DSF), H = Math.round(VH * DSF);
const FPS = 30;
const sleep = ms => new Promise(r => setTimeout(r, ms));

async function typeHuman(page, text, base = 62) {
  for (const ch of text) {
    await page.keyboard.type(ch);
    await sleep(base + Math.random() * 40 + (ch === ' ' ? 25 : 0));
  }
}

async function smoothScroll(page, dy, ms) {
  await page.evaluate(([dy, ms]) => new Promise(res => {
    const el = document.scrollingElement;
    const main = document.querySelector('main') ;
    // The page scrolls in the window or in the main column, whichever can scroll.
    const target = (main && main.scrollHeight > main.clientHeight + 4) ? main : el;
    const y0 = target.scrollTop, t0 = performance.now();
    const ease = t => t < .5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
    const step = now => {
      const t = Math.min(1, (now - t0) / ms);
      target.scrollTop = y0 + dy * ease(t);
      if (t < 1) requestAnimationFrame(step); else res();
    };
    requestAnimationFrame(step);
  }), [dy, ms]);
}

const scenes = {
  // Overview dashboard, held still.
  overview: {
    async setup(p) { await go(p, '/'); await sleep(1500); },
    async act(p) { await sleep(9500); },
  },
  // Indexing Jobs while a full rebuild of MudBlazor runs (queued from a second tab before the recording starts).
  indexing: {
    async setup(p) {
      const q = await p.context().newPage();
      await go(q, '/projects/mudblazor');
      await q.getByRole('button', { name: 'Full rebuild' }).first().click();
      await sleep(800);
      await q.getByRole('button', { name: 'Full rebuild' }).last().click();
      await sleep(300);
      await q.close();
      await go(p, '/indexing');
      await p.getByRole('button', { name: /Cancel run/ }).first().waitFor({ timeout: 30000 });
      await sleep(1200);
    },
    async act(p) { await sleep(8000); },
  },
  // Search: the question is typed, Enter, results appear, the list scrolls up once.
  search: {
    async setup(p) {
      await go(p, '/search'); await sleep(1200);
      await p.locator('.ci-search-row input').first().click();
      await sleep(400);
    },
    async act(p) {
      await sleep(500);
      await typeHuman(p, 'How does Gin match a route with path parameters?', 42);
      await sleep(250);
      await p.keyboard.press('Enter');
      await p.locator('[data-testid=search-result]').first().waitFor({ timeout: 60000 });
      await sleep(1100);
      await smoothScroll(p, 330, 1500);
      await sleep(3500);
    },
  },
  // Architecture map of eShop; one node is selected and its evidence appears.
  graph: {
    async setup(p) {
      await go(p, '/graph/architecture?project=eshop');
      await p.locator('[data-testid=graph-canvas-host] canvas').first().waitFor({ timeout: 60000 });
      await sleep(3500);
      await p.locator('[data-testid=graph-canvas-host]').first().evaluate(e => e.scrollIntoView({ block: 'end' }));
      await sleep(1200);
    },
    async act(p) {
      await sleep(2000);
      await p.mouse.click(646, 474);
      await sleep(6000);
    },
  },
  // Impact analysis of the owners table (Spring PetClinic), the report held still.
  impact: {
    async setup(p) {
      await go(p, '/impact?key=' + encodeURIComponent('table:owners'));
      await p.locator('[data-testid=impact-report], [data-testid=graph-workbench]').first().waitFor({ timeout: 60000 });
      await sleep(3000);
    },
    async act(p) { await sleep(7000); },
  },
  // AI chat: the question is in the box, Enter, the local model streams a cited answer, then its sources are opened.
  chat: {
    async setup(p) {
      await go(p, '/chat'); await sleep(1500);
      await p.getByRole('button', { name: /All my projects/ }).last().click();
      await sleep(500);
      await p.getByRole('radio', { name: 'One project' }).or(p.getByRole('button', { name: 'One project' })).first().click();
      await sleep(500);
      await p.locator('select:has(option:text-is("Gin"))').first().selectOption({ label: 'Gin' });
      await sleep(500);
      await p.getByRole('button', { name: 'Done' }).click();
      await sleep(800);
      const box = p.getByPlaceholder('Ask about your projects or anything else');
      await box.click();
      await box.fill(process.env.Q || 'How do I read a path parameter in a Gin route?');
      await sleep(600);
    },
    async act(p) {
      await sleep(600);
      await p.keyboard.press('Enter');
      await p.getByRole('button', { name: /^Sources/ }).last().waitFor({ timeout: 60000 });
      await sleep(900);
      await p.getByRole('button', { name: /^Sources/ }).last().click();
      await sleep(4500);
    },
  },
  // Integrations & MCP: connect coding agents.
  mcp: {
    async setup(p) { await go(p, '/developers'); await sleep(1500); },
    async act(p) { await sleep(8000); },
  },
  // Models & Embeddings, Hardware tab: the detected GPUs and the automatic choice.
  hardware: {
    async setup(p) {
      await go(p, '/admin/models');
      await p.getByRole('tab', { name: 'Hardware' }).click();
      await sleep(3000);
    },
    async act(p) { await sleep(8000); },
  },
};

const name = process.argv[2];
const scene = scenes[name];
if (!scene) { console.error('scenes:', Object.keys(scenes).join(', ')); process.exit(1); }

const dir = path.resolve('frames', name);
fs.rmSync(dir, { recursive: true, force: true });
fs.mkdirSync(dir, { recursive: true });
fs.mkdirSync('clips', { recursive: true });

const browser = await launch();
const state = await signIn(browser);
const page = await newPage(browser, state);
await scene.setup(page);
await style(page);

const cdp = await page.context().newCDPSession(page);
const frames = [];
let writing = Promise.resolve();
cdp.on('Page.screencastFrame', async ({ data, metadata, sessionId }) => {
  const i = frames.length;
  const file = path.join(dir, String(i).padStart(5, '0') + '.png');
  frames.push({ file, t: metadata.timestamp });
  writing = writing.then(() => fs.promises.writeFile(file, Buffer.from(data, 'base64')));
  try { await cdp.send('Page.screencastFrameAck', { sessionId }); } catch {}
});
// A tiny repaint at the start, so the first frame arrives at t0 even on a still page.
const t0 = Date.now() / 1000;
await cdp.send('Page.startScreencast', { format: 'png', maxWidth: W, maxHeight: H, everyNthFrame: 1 });
await page.evaluate(() => { document.body.style.outline = '0px solid transparent'; requestAnimationFrame(() => document.body.style.outline = ''); });
await scene.act(page);
const t1 = Date.now() / 1000;
await cdp.send('Page.stopScreencast');
await sleep(300);
await writing;
await browser.close();

// Constant frame rate: each output frame shows the latest screencast frame at that time.
const start = frames[0].t;
const total = Math.round((t1 - start) * FPS);
const list = [];
let j = 0;
for (let k = 0; k < total; k++) {
  const tk = start + k / FPS;
  while (j + 1 < frames.length && frames[j + 1].t <= tk) j++;
  list.push(frames[j].file);
}
// ffconcat with per-frame durations would also work; a numbered copy list keeps it simple and exact.
fs.writeFileSync(path.join(dir, 'frames.json'), JSON.stringify(frames.map(f => f.t - frames[0].t)));
const listFile = path.join(dir, 'list.txt');
const lines = [];
let prev = null, count = 0;
for (const f of list) {
  if (f === prev) { count++; continue; }
  if (prev) lines.push(`file '${prev.replace(/\\/g, '/')}'`, `duration ${(count / FPS).toFixed(6)}`);
  prev = f; count = 1;
}
lines.push(`file '${prev.replace(/\\/g, '/')}'`, `duration ${(count / FPS).toFixed(6)}`, `file '${prev.replace(/\\/g, '/')}'`);
fs.writeFileSync(listFile, 'ffconcat version 1.0\n' + lines.join('\n') + '\n');
const out = path.resolve('clips', name + '.mp4');
execFileSync('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'concat', '-safe', '0', '-i', listFile, '-vf', `fps=${FPS},scale=${W}:${H}:flags=lanczos,format=yuv420p`,
  '-c:v', 'libx264', '-preset', 'slow', '-crf', '10', '-tune', 'stillimage', '-r', String(FPS), out]);
const sizes = new Set();
console.log(`${name}: ${frames.length} screencast frames over ${(t1 - start).toFixed(2)} s (${(frames.length / (t1 - start)).toFixed(1)} fps), clip ${total} frames -> ${out}`);
