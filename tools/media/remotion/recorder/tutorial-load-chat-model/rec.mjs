// Records the tutorial "How to load a chat model" in the real app: CDP screencast (lossless PNG frames with timestamps) -> constant
// 30 fps clip, plus an event log (pointer path, clicks, highlighted elements, step labels, where each narration line starts) that the
// Remotion composition draws the pointer, click ripples, rings and zoom from.
//
// Usage: node rec.mjs            -> ../public/clip.mp4, ../src/events.json, raw frames in frames/
// Pacing: each step lasts as long as its narration line (../src/voice.json, from scripts/voice.py) plus a pause, so the picture and the
// voice stay together; the real model load takes as long as it takes.
//
// The device list: the app uses a native <select>; headless Chrome draws no popup for it, so while the pointer chooses, the recorder
// shows the select's own options (texts and disabled states read from the element) in a list under it, then sets the value with
// selectOption, which is the real change (saved and audited by the app).
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { launch, signIn, newPage, go, style, VW, VH, DSF } from './lib.mjs';

const W = Math.round(VW * DSF), H = Math.round(VH * DSF);
const FPS = 30;
const GAP = 0.9; // pause after each line
const sleep = ms => new Promise(r => setTimeout(r, ms));
const now = () => Date.now() / 1000;

const voice = JSON.parse(fs.readFileSync('../../src/compositions/tutorial-load-chat-model/voice.json', 'utf8'));
const dur = id => voice.lines.find(l => l.id === id).duration;

// ------------------------------------------------------------------ event log
const ev = { pointer: [], clicks: [], focus: [], labels: [], lines: [], zoom: [], phases: [] };
let T0 = 0;
const rel = t => +(t - T0).toFixed(3);
let px = VW * 0.62, py = VH * 0.58; // the pointer starts resting in the content area

const easeInOut = t => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2);

async function moveTo(page, x, y, ms = 900) {
  const t0 = now();
  const x0 = px, y0 = py;
  const steps = Math.max(8, Math.round(ms / 16));
  for (let i = 1; i <= steps; i++) {
    const e = easeInOut(i / steps);
    await page.mouse.move(x0 + (x - x0) * e, y0 + (y - y0) * e);
    const due = t0 + (ms / 1000) * (i / steps);
    const wait = (due - now()) * 1000;
    if (wait > 0) await sleep(wait);
  }
  px = x; py = y;
  ev.pointer.push({ t0: rel(t0), t1: rel(now()), x0, y0, x1: x, y1: y });
}

async function centerOf(locator) {
  const b = await locator.boundingBox();
  if (!b) throw new Error('no box for ' + locator);
  return { x: b.x + b.width / 2, y: b.y + b.height / 2, box: b };
}

async function click(page, locator, { ms = 900, real = true, dx = 0, dy = 0 } = {}) {
  const c = await centerOf(locator);
  await moveTo(page, c.x + dx, c.y + dy, ms);
  await sleep(180);
  ev.clicks.push({ t: rel(now()), x: px, y: py });
  if (real) await page.mouse.click(px, py);
  return c;
}

function focusStart(box, { pad = 8, zoom = 1, radius = 10 } = {}) {
  const f = { t0: rel(now()), t1: null, x: box.x - pad, y: box.y - pad, w: box.width + 2 * pad, h: box.height + 2 * pad, radius };
  ev.focus.push(f);
  if (zoom !== 1) ev.zoom.push({ t0: f.t0, t1: null, s: zoom, cx: box.x + box.width / 2, cy: box.y + box.height / 2 });
  return f;
}
function focusEnd() {
  const t = rel(now());
  for (const f of ev.focus) if (f.t1 === null) f.t1 = t;
  for (const z of ev.zoom) if (z.t1 === null) z.t1 = t;
}
function label(text) {
  const t = rel(now());
  for (const l of ev.labels) if (l.t1 === null) l.t1 = t;
  if (text) ev.labels.push({ t0: t, t1: null, text });
}

/** Runs one step while its narration line plays; the step ends GAP s after the line. `at(f)` waits until fraction f of the line. */
async function step(id, fn) {
  const t0 = now();
  ev.lines.push({ id, t: rel(t0) });
  const end = t0 + dur(id) + GAP;
  const at = async f => { const w = (t0 + dur(id) * f - now()) * 1000; if (w > 0) await sleep(w); };
  await fn(at);
  const rest = (end - now()) * 1000;
  if (rest > 0) await sleep(rest);
  console.log(`${id}: ${(now() - t0).toFixed(2)} s (line ${dur(id).toFixed(2)} s)`);
}

async function smoothScroll(page, target, dy, ms) {
  await page.evaluate(([sel, dy, ms]) => new Promise(res => {
    const el = sel ? document.querySelector(sel) : document.scrollingElement;
    const y0 = el.scrollTop, t0 = performance.now();
    const ease = t => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2);
    const tick = n => { const t = Math.min(1, (n - t0) / ms); el.scrollTop = y0 + dy * ease(t); if (t < 1) requestAnimationFrame(tick); else res(); };
    requestAnimationFrame(tick);
  }), [target, dy, ms]);
}

/** Scrolls the page so that the element's top lands at `top` CSS px. */
async function scrollToTop(page, locator, top, ms) {
  const b = await locator.boundingBox();
  await smoothScroll(page, null, b.y - top, ms);
  await sleep(150);
}

// ------------------------------------------------------------------ the dropdown of the native select
async function openList(page, select) {
  return page.evaluate(sel => {
    const s = document.querySelector(sel);
    const r = s.getBoundingClientRect();
    const list = document.createElement('div');
    list.id = 'tut-list';
    const css = getComputedStyle(document.documentElement);
    const surface = css.getPropertyValue('--ci-surface-2').trim() || '#161A22';
    Object.assign(list.style, {
      position: 'fixed', left: r.left + 'px', top: (r.bottom + 4) + 'px', minWidth: r.width + 'px', zIndex: 99999, padding: '4px',
      background: surface, border: '1px solid rgba(230,232,238,0.16)', borderRadius: '8px', boxShadow: '0 12px 32px rgba(0,0,0,0.55)',
      font: getComputedStyle(s).font, color: '#E6E8EE', opacity: '0', transform: 'translateY(-4px)', transition: 'opacity 120ms, transform 120ms',
    });
    const boxes = [];
    [...s.options].forEach((o, i) => {
      const item = document.createElement('div');
      item.textContent = o.textContent.trim();
      item.dataset.value = o.value;
      Object.assign(item.style, { padding: '7px 12px', borderRadius: '6px', whiteSpace: 'nowrap', opacity: o.disabled ? '0.45' : '1' });
      if (o.selected) item.style.fontWeight = '600';
      list.appendChild(item);
    });
    document.body.appendChild(list);
    requestAnimationFrame(() => { list.style.opacity = '1'; list.style.transform = 'none'; });
    for (const item of list.children) { const b = item.getBoundingClientRect(); boxes.push({ value: item.dataset.value, text: item.textContent, x: b.left, y: b.top + 4, w: b.width, h: b.height }); }
    s.focus();
    return boxes;
  }, select);
}
async function hoverItem(page, value) {
  await page.evaluate(v => {
    for (const item of document.querySelectorAll('#tut-list > div')) item.style.background = item.dataset.value === v ? 'rgba(94,234,212,0.16)' : 'transparent';
  }, value);
}
async function closeList(page) {
  await page.evaluate(() => document.getElementById('tut-list')?.remove());
}

// ------------------------------------------------------------------ setup
const dir = path.resolve('frames');
fs.rmSync(dir, { recursive: true, force: true });
fs.mkdirSync(dir, { recursive: true });

const browser = await launch();
const state = await signIn(browser);
const page = await newPage(browser, state);
const helper = await newPage(browser, state, { width: 1280, height: 800 }, 1);

// No model loaded and Granite on Automatic before the recording starts (the state of a fresh installation).
await go(helper, '/admin/ai-models');
for (let k = 0; k < 5; k++) {
  const ej = helper.locator('[data-testid=runtime-eject]');
  if (await ej.count() === 0) break;
  await ej.first().click(); await sleep(3000);
}
const MODEL = process.env.MODEL || 'granite-3.3';
const helperSelect = helper.locator(`[data-testid=ai-catalog-entry][data-model*="${MODEL}"] select`).first();
if ((await helperSelect.inputValue()) !== '') { await helperSelect.selectOption(''); await sleep(1500); }
await go(helper, '/chat');
// An empty conversation list on the chat page the video starts on (earlier test questions removed).
if (await helper.getByRole('button', { name: 'Delete all conversations' }).count()) {
  await helper.getByRole('button', { name: 'Delete all conversations' }).click();
  await sleep(800);
  await helper.getByRole('button', { name: /Delete/ }).last().click();
  await sleep(1500);
  await go(helper, '/chat');
}

await go(page, '/chat');
await sleep(1500);
await page.mouse.move(px, py);
await style(page);

// ------------------------------------------------------------------ recording
const cdp = await page.context().newCDPSession(page);
const frames = [];
let writing = Promise.resolve();
cdp.on('Page.screencastFrame', async ({ data, metadata, sessionId }) => {
  const file = path.join(dir, String(frames.length).padStart(5, '0') + '.png');
  frames.push({ file, t: metadata.timestamp });
  writing = writing.then(() => fs.promises.writeFile(file, Buffer.from(data, 'base64')));
  try { await cdp.send('Page.screencastFrameAck', { sessionId }); } catch {}
});
await cdp.send('Page.startScreencast', { format: 'png', maxWidth: W, maxHeight: H, everyNthFrame: 1 });
T0 = now();
await page.evaluate(() => { document.body.style.outline = '0px solid transparent'; requestAnimationFrame(() => (document.body.style.outline = '')); });
await sleep(1200); // a calm second on the chat page before the first word

// 0 · what this is
await step('intro', async () => {});

// 1 · open Local AI models (the sidebar scrolls down to its AI group first)
await step('open', async at => {
  label('1 · Open Local AI models');
  const nav = page.locator('nav a', { hasText: 'Local AI models' }).first();
  const scroller = await nav.evaluate(a => { let e = a.parentElement; while (e && !(e.scrollHeight > e.clientHeight + 4 && /auto|scroll/.test(getComputedStyle(e).overflowY))) e = e.parentElement; if (!e) return null; e.dataset.tutScroll = '1'; return '[data-tut-scroll="1"]'; });
  await moveTo(page, 150, 520, 900);
  const b0 = await nav.boundingBox();
  if (scroller && b0.y + b0.height > VH - 90) { await smoothScroll(page, scroller, b0.y - (VH - 220), 900); await sleep(250); }
  const c = await centerOf(nav);
  await moveTo(page, c.x - 30, c.y, 800);
  focusStart(c.box, { pad: 4, zoom: 1.12 });
  await sleep(1000);
  await at(0.8);
  ev.clicks.push({ t: rel(now()), x: px, y: py });
  await page.mouse.click(px, py);
  await page.waitForURL(/\/admin\/ai-models/);
  await page.locator('[data-testid=ai-catalog]').waitFor();
  await style(page);
  await sleep(500);
  focusEnd();
});

// 2 · pick a model: scroll to the curated models, Granite is installed
const card = page.locator(`[data-testid=ai-catalog-entry][data-model*="${MODEL}"]`).first();
await step('pick', async at => {
  label('2 · Pick a model');
  await moveTo(page, 900, 420, 700);
  await scrollToTop(page, card, 96, 1800);
  const head = card.locator('h3').first();
  const hb = await head.boundingBox();
  const badge = await card.locator('[data-testid=ai-installed-badge]').boundingBox();
  const box = { x: hb.x, y: hb.y, width: Math.max(badge.x + badge.width, hb.x + hb.width) - hb.x, height: hb.height };
  await at(0.25);
  await moveTo(page, badge.x + badge.width + 40, hb.y + hb.height / 2 + 14, 900);
  focusStart(box, { pad: 10, zoom: 1.15 });
  await at(0.95);
  focusEnd();
});

// 3 · choose the device: Automatic, CPU only, or one GPU; RTX 5080
await step('device', async at => {
  label('3 · Choose the device');
  const select = card.locator('[data-testid=model-device-select] select, select').first();
  // Keep the select and its list in view.
  const sb = await select.boundingBox();
  if (sb.y > VH - 300) { await smoothScroll(page, null, sb.y - (VH - 330), 900); await sleep(200); }
  const c = await click(page, select, { real: false, ms: 900 });
  const sid = await select.evaluate(s => (s.id ? '#' + CSS.escape(s.id) : null));
  focusStart(c.box, { pad: 6, zoom: 1.18 });
  const items = await openList(page, sid);
  focusEnd();
  const listBox = { x: Math.min(...items.map(i => i.x)), y: c.box.y, width: Math.max(...items.map(i => i.x + i.w)) - Math.min(...items.map(i => i.x)), height: items.at(-1).y + items.at(-1).h - c.box.y };
  focusStart(listBox, { pad: 6, zoom: 1.18 });
  const auto = items[0];
  const cpu = items.find(i => i.value === 'cpu');
  const gpu = items.find(i => i.value.startsWith('gpu:') && /5080/.test(i.text));
  const others = items.filter(i => i !== auto && i !== cpu && i !== gpu);
  const over = async (i, f, ms = 600) => { await at(f); await moveTo(page, i.x + 60, i.y + i.h / 2, ms); await hoverItem(page, i.value); };
  await over(auto, 0.12);
  await over(cpu, 0.34);
  if (others[0]) await over(others[0], 0.58);
  await over(gpu, others[0] ? 0.72 : 0.62);
  await at(0.9);
  ev.clicks.push({ t: rel(now()), x: px, y: py });
  await closeList(page);
  focusEnd();
  await select.selectOption(gpu.value);
  await sleep(1200);
  console.log('device chosen:', gpu.text, '->', await select.inputValue(), 'sid', sid);
  focusStart((await select.boundingBox()), { pad: 6, zoom: 1.12 });
  await sleep(1000);
  focusEnd();
});

// 4 · load: click Load, then straight back up to "Loaded models" to watch the warm-up on the model's card
const rcard = page.locator(`[data-testid=runtime-model][data-model*="${MODEL}"]`).first();
await step('load', async at => {
  label('4 · Load it');
  const load = card.locator('[data-testid=ai-load-model]').first();
  const c = await click(page, load, { ms: 800, real: false });
  focusStart(c.box, { pad: 6, zoom: 1.15 });
  await at(0.1);
  await page.mouse.click(px, py);
  await sleep(350);
  focusEnd();
  await rcard.waitFor({ timeout: 30000 });
  await moveTo(page, 1180, 330, 500);
  await scrollToTop(page, rcard, 84, 1000);
  const act = rcard.locator('[data-testid=runtime-activity]').first();
  const ab = await act.boundingBox();
  const hb = await rcard.locator('.ci-rt-card-head').first().boundingBox();
  focusStart({ x: hb.x, y: hb.y, width: hb.width, height: ab.y + ab.height - hb.y }, { pad: 8, zoom: 1.12 });
  // The load phases as the card shows them (scripts/retime.py speeds up a long GPU self-test wait from these).
  let last = '';
  for (let i = 0; i < 1800; i++) {
    const r = await rcard.evaluate(c => { const l = c.querySelector('[data-testid=runtime-load-progress]'); return c.dataset.state === 'ready' ? 'ready' : (l ? l.dataset.phase : c.dataset.state); }).catch(() => 'gone');
    if (r !== last) { ev.phases.push({ t: rel(now()), phase: r }); last = r; }
    if (r === 'ready' || r === 'gone') break;
    await sleep(100);
  }
  await sleep(700);
  focusEnd();
});
const readyAt = await rcard.getAttribute('data-state');
console.log('state after warm-up:', readyAt);

// 5 · it runs: device, memory, speed (a question is asked in another tab, so the card shows a live answer)
await step('running', async at => {
  label('5 · Check that it runs');
  const box = helper.getByPlaceholder('Ask about your projects or anything else');
  await box.fill(process.env.Q || 'In two sentences, what is a knowledge graph?');
  await box.press('Enter');
  const metric = id => rcard.locator(`[data-testid=${id}]`).first().locator('xpath=..');
  const dev = await metric('runtime-device').boundingBox();
  await at(0.12);
  await moveTo(page, dev.x + dev.width * 0.6, dev.y + dev.height + 22, 800);
  focusStart(dev, { pad: 8, zoom: 1.1 });
  await at(0.42);
  focusEnd();
  const mem = rcard.locator('[data-testid=runtime-memory-model]').first();
  const memBox = (await mem.count()) ? await mem.locator('xpath=..').boundingBox() : null;
  if (memBox) { await moveTo(page, memBox.x + memBox.width * 0.6, memBox.y + memBox.height + 22, 700); focusStart(memBox, { pad: 8, zoom: 1.1 }); }
  await at(0.68);
  focusEnd();
  const sp = await metric('runtime-speed').boundingBox();
  await moveTo(page, sp.x + sp.width * 0.5, sp.y + sp.height + 22, 700);
  focusStart(sp, { pad: 8, zoom: 1.1 });
  await at(1.0);
  await sleep(600);
  focusEnd();
});

// 6 · eject
await step('unload', async at => {
  label('6 · Eject when done');
  // Wait for the answer to finish so Eject unloads at once.
  await page.locator(`[data-testid=runtime-model][data-model*="${MODEL}"][data-state="ready"]`).first().waitFor({ timeout: 60000 }).catch(() => {});
  const ej = rcard.locator('[data-testid=runtime-eject]').first();
  const eb = await ej.boundingBox();
  if (eb.y > VH - 120 || eb.y < 70) { await smoothScroll(page, null, eb.y - (VH - 260), 900); await sleep(200); }
  const c = await click(page, ej, { ms: 900, real: false });
  focusStart(c.box, { pad: 6, zoom: 1.12 });
  await at(0.62);
  await page.mouse.click(px, py);
  await sleep(900);
  focusEnd();
});

// close
await step('close', async () => {
  label(null);
  await moveTo(page, px + 160, py - 60, 1200);
});
await sleep(1500);
const t1 = now();
await cdp.send('Page.stopScreencast');
await sleep(300);
await writing;
await browser.close();

// ------------------------------------------------------------------ constant frame rate clip and the event log
const start = frames[0].t;
const shift = +(start - T0).toFixed(3); // events are relative to T0; the clip starts at the first frame
const total = Math.round((t1 - start) * FPS);
const list = [];
let j = 0;
for (let k = 0; k < total; k++) {
  const tk = start + k / FPS;
  while (j + 1 < frames.length && frames[j + 1].t <= tk) j++;
  list.push(frames[j].file);
}
const lines = [];
let prev = null, count = 0;
for (const f of list) {
  if (f === prev) { count++; continue; }
  if (prev) lines.push(`file '${prev.replace(/\\/g, '/')}'`, `duration ${(count / FPS).toFixed(6)}`);
  prev = f; count = 1;
}
lines.push(`file '${prev.replace(/\\/g, '/')}'`, `duration ${(count / FPS).toFixed(6)}`, `file '${prev.replace(/\\/g, '/')}'`);
const shiftAll = o => { for (const k of ['t', 't0', 't1']) if (typeof o[k] === 'number') o[k] = +(o[k] - shift).toFixed(3); return o; };
for (const k of Object.keys(ev)) ev[k].forEach(shiftAll);
fs.writeFileSync('../../src/compositions/tutorial-load-chat-model/events-raw.json', JSON.stringify({ fps: FPS, viewport: { w: VW, h: VH, dsf: DSF }, clipFrames: total, ...ev }, null, 1));
const listFile = path.join(dir, 'list.txt');
fs.writeFileSync(listFile, 'ffconcat version 1.0\n' + lines.join('\n') + '\n');
fs.mkdirSync('../../public/tutorial-load-chat-model', { recursive: true });
execFileSync('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'concat', '-safe', '0', '-i', listFile, '-vf', `fps=${FPS},scale=${W}:${H + (H % 2)}:flags=lanczos,format=yuv420p`,
  '-c:v', 'libx264', '-preset', 'slow', '-crf', '12', '-r', String(FPS), path.resolve('clip-raw.mp4')]);
console.log(`${frames.length} screencast frames over ${(t1 - start).toFixed(2)} s (${(frames.length / (t1 - start)).toFixed(1)} fps), clip ${total} frames`);
