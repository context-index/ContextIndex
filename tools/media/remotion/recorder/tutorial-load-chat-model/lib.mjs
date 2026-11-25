import { chromium } from 'playwright-core';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

// The app runs on loopback with a temporary copy of the docs demo data (see ../README.md). PORT and SCRATCH come from the environment.
export const BASE = process.env.CI_BASE || 'http://127.0.0.1:5391';
export const SCRATCH = (process.env.SCRATCH || path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..')).replace(/\\/g, '/');
const EXE = process.env.CHROME || 'C:/Program Files/Google/Chrome/Application/chrome.exe';
// 1440 x 810 CSS pixels at device scale 1.5 = 2160 x 1215 frames: the composition shows them at 1600 x 900 and can zoom in
// up to about 1.3x without losing sharpness.
export const VW = 1440, VH = 810, DSF = 1.5;

// Capture style: no scrollbars, the live resource indicator hidden (as in the documentation captures).
const CSS = '::-webkit-scrollbar { display: none; } html { scrollbar-width: none; } [data-testid=resource-indicator] { visibility: hidden !important; }';

// Neutral paths instead of the scratchpad's (as the docs captures do, tools/showcase/Docs/ShownPaths.cs).
function swapScript(scratch) {
  const esc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const pathOf = p => p.replace(/[\\/]+$/, '').split(/[\\/]/).map(esc).join('[\\\\/]');
  const rules = [
    [new RegExp(pathOf(scratch + '/tut-run/data'), 'gi'), 'D:\\ContextIndex\\data'],
    [new RegExp(pathOf(scratch + '/docs-b/work/repos'), 'gi'), 'D:\\src'],
    [new RegExp(pathOf(scratch + '/docs-b/work/cache'), 'gi'), 'D:\\ContextIndex\\cache'],
    [new RegExp(pathOf(scratch + '/tut-app/publish'), 'gi'), 'C:\\Program Files\\ContextIndex'],
    [new RegExp(pathOf(scratch), 'gi'), 'D:\\ContextIndex'],
  ];
  const swap = t => { for (const [a, b] of rules) t = t.replace(a, b); return t; };
  const run = () => {
    if (!document.body) return;
    const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    while (w.nextNode()) {
      const n = w.currentNode;
      if (/scratchpad|tut-|docs-b/i.test(n.textContent)) { const s = swap(n.textContent); if (s !== n.textContent) n.textContent = s; }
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

export async function newPage(browser, state, viewport = { width: VW, height: VH }, dsf = DSF) {
  const ctx = await browser.newContext({
    baseURL: BASE, storageState: state, locale: 'en-US', timezoneId: 'Europe/Zurich', colorScheme: 'dark',
    viewport, deviceScaleFactor: dsf,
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
    if (document.getElementById('tut-style')) return;
    const carrier = document.querySelector('script[nonce], style[nonce], link[nonce]');
    const nonce = carrier ? (carrier.nonce || carrier.getAttribute('nonce')) : '';
    const s = document.createElement('style'); s.id = 'tut-style'; s.nonce = nonce; s.textContent = css; document.head.appendChild(s);
  }, CSS);
}

export async function go(page, url) {
  await page.goto(url);
  await page.waitForLoadState('networkidle').catch(() => {});
  await style(page);
  await page.waitForTimeout(800);
}
