#!/usr/bin/env node
// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Opens pages of the finished build in a browser and checks that their screenshots load from the images repository
// (docs-images.config.json). CI runs it after `npm run build` (.github/workflows/docs-site.yml); it needs the published images.
//
//   node scripts/check-built-images.mjs [--build <dir>] [--channel chrome] [--allow-missing]
//
// Five pages, chosen from the pages that show a current capture in that language and theme: English light and dark, German, French and
// Arabic dark (right to left), on the latest release and Next. On each one, every screenshot must
//   - be an https address below the configured base of the page's version, answered with 200,
//   - and, when it is visible in the theme, have a natural width above 0 in the browser.
// A last page is opened with the images blocked: it must show the fallback text instead of a broken image.
//
// `--allow-missing` turns a case with no current capture at all, or a fallback-text notice on the chosen page, into a warning instead of
// a failure: regeneration is deferred to the pre-public pass (AGENTS.md), so Next can show no current capture for a given language and
// theme for a while. It never softens a real defect (wrong theme or direction, a broken image address, no natural width).
import {createServer} from 'node:http';
import {readFileSync, statSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {parseArgs} from 'node:util';
import screenshots from './current-screenshots.cjs';
import versions from './docs-versions.cjs';
import {pagesWithScreenshots} from './docs-pages.mjs';
import {imageBase} from '../src/components/imageUrl.ts';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

/** The pages to open; `last`: the latest release (the unprefixed /docs), else Next. */
const CASES = [
  {locale: 'en', theme: 'light', last: true},
  {locale: 'en', theme: 'dark', last: false},
  {locale: 'ar', theme: 'dark', last: true},
  {locale: 'de', theme: 'light', last: false},
  {locale: 'fr', theme: 'dark', last: true},
];

const TYPES = {'.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.svg': 'image/svg+xml', '.webp': 'image/webp', '.png': 'image/png', '.woff2': 'font/woff2'};

/** The file of the build a request gets, like GitHub Pages: the file, <path>.html or <path>/index.html; null: none, or outside the build. */
export function builtFile(build, pathname) {
  const root = path.resolve(build);
  const base = path.resolve(root, `.${path.posix.normalize(`/${decodeURIComponent(pathname)}`)}`);
  if (base !== root && !base.startsWith(root + path.sep)) return null;
  const index = path.join(base, 'index.html');
  return (pathname.endsWith('/') ? [index] : [base, `${base}.html`, index])
    .find(file => statSync(file, {throwIfNoEntry: false})?.isFile()) ?? null;
}

/** The page with the most current captures of a language and theme in a version: {version, route, count}; null when none has any. */
export function pageFor({locale, theme, last}, siteDir, build) {
  const route = versions.versionRoutes(siteDir).find(item => item.last === last) ?? versions.versionRoutes(siteDir)[0];
  const ready = new Set();
  for (const variant of screenshots.variantsOf(route.name, siteDir)) {
    if (variant.image && variant.language === locale && variant.theme === theme) ready.add(variant.id);
  }
  const prefix = `${locale === versions.LOCALES[0] ? '' : `/${locale}`}/docs${route.path ? `/${route.path}` : ''}`;
  return pagesWithScreenshots(siteDir, route.name, locale)
    .map(({page, shots}) => ({version: route.name, route: `${prefix}/${page}`, count: shots.filter(shot => ready.has(shot.name)).length}))
    .filter(page => page.count > 0 && builtFile(build, page.route))
    .sort((a, b) => b.count - a.count || a.route.localeCompare(b.route))[0] ?? null;
}

/** In the browser: loads the visible screenshots and describes all of them. */
async function inspect() {
  const images = [...document.querySelectorAll('img[data-screenshot]')];
  const result = [];
  for (const image of images) {
    const visible = image.getClientRects().length > 0;
    if (visible) {
      image.scrollIntoView({block: 'center'});
      const end = Date.now() + 30000;
      while (image.isConnected && !(image.complete && image.naturalWidth > 0) && Date.now() < end) await new Promise(resolve => setTimeout(resolve, 100));
    }
    result.push({name: image.dataset.screenshot, src: image.src, visible, naturalWidth: image.naturalWidth, width: image.width, height: image.height});
  }
  return {
    images: result,
    failed: [...document.querySelectorAll('[data-screenshot-failed]')].map(element => element.dataset.screenshotFailed),
    theme: document.documentElement.dataset.theme,
    dir: document.documentElement.dir,
  };
}

/**
 * Whether a problem is a capture that is missing or outdated (expected with `--allow-missing`: regeneration is deferred to the
 * pre-public pass, see AGENTS.md), rather than a real defect in a page that does show a current capture.
 */
export const isCoverageGap = problem => problem === 'no built page shows a current capture in this language and theme' || problem.endsWith(': shows the fallback text');

/** The problems of one page as `inspect` described it. */
export function problemsOf(page, {locale, theme}, base, status) {
  const problems = [];
  if (page.theme !== theme) problems.push(`the theme is ${page.theme}, expected ${theme}`);
  if ((page.dir === 'rtl') !== (locale === 'ar')) problems.push(`the direction is ${page.dir}`);
  if (!page.images.some(image => image.visible)) problems.push('no screenshot is visible');
  for (const name of page.failed) problems.push(`${name}: shows the fallback text`);
  for (const image of page.images) {
    if (!image.src.startsWith('https://') || !image.src.startsWith(base)) problems.push(`${image.name}: ${image.src} is not below ${base}`);
    if (status.get(image.src) !== 200) problems.push(`${image.name}: ${image.src} answers ${status.get(image.src)}`);
    if (image.visible && !(image.naturalWidth > 0)) problems.push(`${image.name}: ${image.src} has no natural width in the browser`);
    if (image.visible && !(image.width > 0 && image.height > 0)) problems.push(`${image.name}: takes no room on the page`);
  }
  return problems;
}

/** The HTTP status of an address; tried again when the host is busy or not reachable. */
async function statusOf(url) {
  let status = 'no answer';
  for (let attempt = 0; attempt < 4; attempt++) {
    if (attempt > 0) await new Promise(resolve => setTimeout(resolve, 2000 * 2 ** attempt));
    try {
      const response = await fetch(url, {method: 'HEAD', signal: AbortSignal.timeout(20000)});
      status = response.status;
      if (status !== 429 && status < 500) return status;
    } catch (error) {
      status = error.message;
    }
  }
  return status;
}

async function main() {
  const {values} = parseArgs({options: {build: {type: 'string'}, channel: {type: 'string', default: 'chrome'}, 'allow-missing': {type: 'boolean', default: false}}});
  const build = path.resolve(values.build ?? path.join(site, 'build'));
  const config = screenshots.readImagesConfig(site);
  const {chromium} = await import('playwright-core');

  const server = createServer((request, response) => {
    const file = builtFile(build, new URL(request.url, 'http://localhost').pathname);
    response.writeHead(file ? 200 : 404, {'Content-Type': TYPES[path.extname(file ?? '')] ?? 'application/octet-stream'});
    response.end(file ? readFileSync(file) : '');
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const origin = `http://127.0.0.1:${server.address().port}`;
  const browser = await chromium.launch({channel: values.channel});
  let failures = 0;
  const report = (title, problems) => {
    const real = values['allow-missing'] ? problems.filter(problem => !isCoverageGap(problem)) : problems;
    console.log(`${real.length > 0 ? 'FAILED' : 'ok    '} ${title}`);
    for (const problem of problems) console.error(`  ${real.includes(problem) ? '' : '(deferred, not failing) '}${problem}`);
    failures += real.length;
  };
  try {
    const open = async (route, theme, block) => {
      const page = await browser.newPage({viewport: {width: 1280, height: 900}});
      if (block) await page.route(url => url.href.startsWith(block), request => request.abort());
      await page.goto(`${origin}${route}?ci-theme=${theme}`, {waitUntil: 'load'});
      return page;
    };
    for (const item of CASES) {
      const chosen = pageFor(item, site, build);
      const title = `${item.locale} ${item.theme} ${chosen ? `${chosen.route} (${chosen.version})` : ''}`;
      if (!chosen) {
        report(title, ['no built page shows a current capture in this language and theme']);
        continue;
      }
      const page = await open(chosen.route, item.theme);
      const found = await page.evaluate(inspect);
      const status = new Map();
      for (const src of new Set(found.images.map(image => image.src))) status.set(src, await statusOf(src));
      report(`${title}: ${found.images.length} images`, problemsOf(found, item, imageBase(config, chosen.version), status));
      await page.close();
    }

    const blocked = pageFor(CASES[0], site, build);
    if (blocked) {
      const page = await open(blocked.route, 'light', imageBase(config, blocked.version));
      // A blocked image is swapped for the fallback text while it scrolls into view, so the element may detach: the wait below decides.
      await page.locator('img[data-screenshot]:visible, [data-screenshot-failed]:visible').first().scrollIntoViewIfNeeded().catch(() => {});
      const shown = await page.locator('[data-screenshot-failed]:visible').first().waitFor({timeout: 30000}).then(() => true, () => false);
      report(`fallback text with the images blocked: ${blocked.route}`, shown ? [] : ['no fallback text appeared']);
      await page.close();
    }
  } finally {
    await browser.close();
    server.close();
  }
  if (failures > 0) throw new Error(`${failures} problems with the screenshots of the built pages.`);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => {
    console.error(error.message);
    process.exit(1);
  });
}
