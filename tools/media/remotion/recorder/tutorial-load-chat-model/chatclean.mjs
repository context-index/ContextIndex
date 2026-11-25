// Deletes all conversations of the demo admin (the chat page the tutorial starts on shows an empty list).
import { launch, signIn, newPage, go } from './lib.mjs';
const b = await launch(); const s = await signIn(b); const p = await newPage(b, s);
await go(p, '/chat');
await p.getByRole('button', { name: 'Delete all conversations' }).click();
await p.waitForTimeout(800);
await p.getByRole('button', { name: /Delete/ }).last().click();
await p.waitForTimeout(1500);
await go(p, '/chat'); await p.waitForTimeout(1000);
await p.screenshot({ path: 'probe/chatclean.png' });
await b.close();
