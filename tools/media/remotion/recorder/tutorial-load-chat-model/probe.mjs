// Looks at the Local AI models page before a recording: screenshots and the boxes of the elements the tutorial uses.
// Usage: node probe.mjs [eject]   (eject: unloads every loaded model and sets Granite's device back to Automatic first)
import fs from 'node:fs';
import { launch, signIn, newPage, go } from './lib.mjs';

fs.mkdirSync('probe', { recursive: true });
const b = await launch();
const state = await signIn(b);
const p = await newPage(b, state);
await go(p, '/admin/ai-models');
await p.waitForTimeout(1500);

const info = await p.evaluate(() => {
  const box = e => { if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.x), y: Math.round(r.y + scrollY), w: Math.round(r.width), h: Math.round(r.height) }; };
  const entries = [...document.querySelectorAll('[data-testid=ai-catalog-entry]')].map(e => ({
    model: e.dataset.model, name: e.querySelector('h3')?.textContent, installed: !!e.querySelector('[data-testid=ai-installed-badge]'), box: box(e),
    select: e.querySelector('[data-testid=model-device-select]') ? [...e.querySelector('select').options].map(o => ({ v: o.value, t: o.textContent, d: o.disabled, s: o.selected })) : null,
    load: box(e.querySelector('[data-testid=ai-load-model]')), eject: box(e.querySelector('[data-testid=ai-eject]')),
  }));
  return {
    scrollHeight: document.scrollingElement.scrollHeight, inner: innerHeight,
    main: (() => { const m = document.querySelector('main'); return m ? { sh: m.scrollHeight, ch: m.clientHeight } : null; })(),
    nav: box([...document.querySelectorAll('a')].find(a => a.textContent.trim() === 'Local AI models')),
    runtime: box(document.querySelector('[data-testid=runtime-panel]')),
    models: [...document.querySelectorAll('[data-testid=runtime-model]')].map(e => ({ model: e.dataset.model, state: e.dataset.state, box: box(e) })),
    catalog: box(document.querySelector('[data-testid=ai-catalog]')),
    entries,
  };
});
console.log(JSON.stringify(info, null, 1));

if (process.argv[2] === 'eject') {
  for (let k = 0; k < 5; k++) {
    const ej = p.locator('[data-testid=runtime-eject]');
    if (await ej.count() === 0) break;
    await ej.first().click(); await p.waitForTimeout(2500);
  }
  const sel = p.locator('[data-testid=ai-catalog-entry][data-model*="granite-3.3"] [data-testid=model-device-select] select, [data-testid=ai-catalog-entry][data-model*="granite-3.3"] select').first();
  if (await sel.count()) { await sel.selectOption(''); await p.waitForTimeout(1500); }
  console.log('ejected; granite device -> Automatic');
}

for (let i = 0, y = 0; i < 8; i++, y += 700) {
  await p.evaluate(y => window.scrollTo(0, y), y);
  await p.waitForTimeout(400);
  await p.screenshot({ path: `probe/page-${i}.png` });
}
await b.close();
