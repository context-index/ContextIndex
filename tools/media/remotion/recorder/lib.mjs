import { chromium } from 'playwright-core';
export const BASE = 'http://127.0.0.1:5287';
export const SCRATCH = 'C:/Users/husam/AppData/Local/Temp/claude/b16908465ce11c49/aa05190e-40aa-4c48-b196-482db55ba222/scratchpad';
const EXE = 'C:/Program Files/Google/Chrome/Application/chrome.exe';
export const VW = 1440, VH = 810, DSF = 1.2;

// Capture style: no scrollbars, the live resource indicator hidden (as in the documentation captures).
const CSS = '::-webkit-scrollbar { display: none; } html { scrollbar-width: none; } [data-testid=resource-indicator] { visibility: hidden !important; }';

// Neutral paths instead of the scratchpad's (as the docs captures do, tools/showcase/Docs/ShownPaths.cs).
function swapScript(scratch) {
  const work = scratch;
  const esc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const pathOf = p => p.replace(/[\\/]+$/, '').split(/[\\/]/).map(esc).join('[\\\\/]');
  const rules = [
    [new RegExp(pathOf(work + '/v4-run/data'), 'gi'), 'D:\\ContextIndex\\data'],
    [new RegExp(pathOf(work + '/docs-b/work/repos'), 'gi'), 'D:\\src'],
    [new RegExp(pathOf(work + '/docs-b/work/cache'), 'gi'), 'D:\\ContextIndex\\cache'],
    [new RegExp(pathOf(work + '/v4-app'), 'gi'), 'C:\\Program Files\\ContextIndex'],
    [new RegExp(pathOf(work), 'gi'), 'D:\\ContextIndex'],
  ];
  const swap = t => { for (const [a, b] of rules) t = t.replace(a, b); return t; };
  const run = () => {
    if (!document.body) return;
    const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    while (w.nextNode()) {
      const n = w.currentNode;
      if (/scratchpad|v4-|docs-b/i.test(n.textContent)) { const s = swap(n.textContent); if (s !== n.textContent) n.textContent = s; }
    }
    for (const i of document.querySelectorAll('input, textarea')) { const s = swap(i.value); if (s !== i.value) i.value = s; }
    for (const e of document.querySelectorAll('[title]')) { const s = swap(e.title); if (s !== e.title) e.title = s; }
  };
  const start = () => { run(); new MutationObserver(run).observe(document.body, { childList: true, subtree: true, characterData: true }); };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start();
}

export async function launch() {
  return chromium.launch({ executablePath: EXE, headless: true, args: ['--force-color-profile=srgb'] });
}

export async function signIn(browser) {
  const ctx = await browser.newContext({ baseURL: BASE, locale: 'en-US' });
  const page = await ctx.newPage();
  await page.goto('/account/login');
  await page.getByLabel('User name').fill('admin');
  await page.getByLabel('Password').fill('Showcase-Demo-Password-1');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.waitForURL(u => !u.toString().includes('/account/login'));
  if (page.url().includes('recovery-codes')) {
    await page.getByLabel('I have saved my recovery codes').check();
    await page.getByRole('button', { name: 'Continue' }).click();
    await page.waitForURL(u => !u.toString().includes('recovery-codes'));
  }
  const state = await ctx.storageState();
  await ctx.close();
  return state;
}

export async function newPage(browser, state) {
  const ctx = await browser.newContext({
    baseURL: BASE, storageState: state, locale: 'en-US', timezoneId: 'Europe/Zurich', colorScheme: 'dark',
    viewport: { width: VW, height: VH }, deviceScaleFactor: DSF,
  });
  await ctx.addCookies([{ name: '.AspNetCore.Culture', value: 'c=en|uic=en', url: BASE }]);
  await ctx.addInitScript("try { localStorage.setItem('ci-theme', 'dark'); } catch (e) {}");
  await ctx.addInitScript(swapScript, SCRATCH);
  const page = await ctx.newPage();
  page.setDefaultTimeout(60000);
  return page;
}

export async function style(page) {
  await page.evaluate(css => {
    if (document.getElementById('v4-style')) return;
    const carrier = document.querySelector('script[nonce], style[nonce], link[nonce]');
    const nonce = carrier ? (carrier.nonce || carrier.getAttribute('nonce')) : '';
    const s = document.createElement('style'); s.id = 'v4-style'; s.nonce = nonce; s.textContent = css; document.head.appendChild(s);
  }, CSS);
}

export async function go(page, url) {
  await page.goto(url);
  await page.waitForLoadState('networkidle').catch(() => {});
  await style(page);
  await page.waitForTimeout(800);
}
