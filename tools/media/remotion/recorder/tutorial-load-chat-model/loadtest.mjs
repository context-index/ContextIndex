// Measures how long a load of the model takes (phases as the card shows them), then ejects it. Usage: node loadtest.mjs [device-value]
import { launch, signIn, newPage, go } from './lib.mjs';
const b = await launch(); const s = await signIn(b); const p = await newPage(b, s);
await go(p, '/admin/ai-models');
const card = p.locator('[data-testid=ai-catalog-entry][data-model*="granite-3.3"]').first();
if (process.argv[2]) { await card.locator('select').selectOption(process.argv[2]); await p.waitForTimeout(1500); }
const t0 = Date.now(); await card.locator('[data-testid=ai-load-model]').click();
let last = '';
for (let i = 0; i < 600; i++) {
  const r = await p.evaluate(() => { const c = document.querySelector('[data-testid=runtime-model][data-model*="granite-3.3"]'); if (!c) return 'none'; const l = c.querySelector('[data-testid=runtime-load-progress]'); return c.dataset.state + ' ' + (l ? l.dataset.phase + ' ' + l.dataset.percent : ''); });
  if (r !== last) { console.log(((Date.now() - t0) / 1000).toFixed(2), r); last = r; }
  if (r.startsWith('ready')) break;
  await p.waitForTimeout(100);
}
await p.screenshot({ path: 'probe/loaded.png' });
const dev = await p.locator('[data-testid=runtime-device]').first().textContent();
console.log('device:', dev);
await p.locator('[data-testid=runtime-eject]').first().click(); await p.waitForTimeout(3000);
await card.locator('select').selectOption(''); await p.waitForTimeout(1000);
await b.close();
