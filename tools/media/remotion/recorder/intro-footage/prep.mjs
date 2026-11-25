import { launch, signIn, newPage, go } from './lib.mjs';
const b = await launch();
const state = await signIn(b);
const p = await newPage(b, state);
const mode = process.argv[2] || 'all';
if (mode === 'all' || mode === 'index') {
  await go(p, '/projects');
  const buttons = p.getByRole('button', { name: /^Index .* now$/ });
  const n = await buttons.count();
  for (let i = 0; i < n; i++) { await buttons.nth(i).click(); await p.waitForTimeout(500); }
  console.log('queued', n);
  await p.waitForTimeout(60000);
}
if (mode === 'all' || mode === 'ack') {
  await go(p, '/');
  await p.locator('button[aria-label*="otification"]').first().click();
  await p.waitForTimeout(1500);
  for (let k = 0; k < 30; k++) {
    const ack = p.getByRole('button', { name: /^Acknowledge/ });
    if (await ack.count() === 0) break;
    await ack.first().click(); await p.waitForTimeout(800);
  }
  await p.screenshot({ path: 'probe/drawer.png' });
}
if (mode === 'chatclean') {
  await go(p, '/chat');
  await p.getByRole('button', { name: 'Delete all conversations' }).click();
  await p.waitForTimeout(800);
  await p.screenshot({ path: 'probe/delconfirm.png' });
  await p.getByRole('button', { name: /Delete/ }).last().click();
  await p.waitForTimeout(1500);
  await p.screenshot({ path: 'probe/chatclean.png' });
}
if (mode === 'all' || mode === 'status') {
  await go(p, '/'); await p.waitForTimeout(1000); await p.screenshot({ path: 'probe/home2.png' });
}
await b.close();
