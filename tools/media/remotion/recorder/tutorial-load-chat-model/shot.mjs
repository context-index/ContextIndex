import { launch, signIn, newPage, go } from './lib.mjs';
const b = await launch(); const s = await signIn(b); const p = await newPage(b, s);
for (const u of process.argv.slice(2)) { await go(p, u); await p.waitForTimeout(1500); await p.screenshot({ path: 'probe/shot-' + u.replace(/\W+/g, '_') + '.png' }); }
await b.close();
