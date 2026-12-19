// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
const {createHash} = require('node:crypto');
const {existsSync, readFileSync, statSync} = require('node:fs');
const path = require('node:path');
const {screenshotManifestFile, servedPath, versionImagePath} = require('./docs-versions.cjs');

const site = path.resolve(__dirname, '..');
const metadataPath = path.join(site, 'src/data/screenshots.json');
const registryPath = path.resolve(site, '../tools/media/screenshots/screenshots.registry.json');

const paths = siteDir => ({
  metadata: siteDir === site ? metadataPath : path.join(siteDir, 'src/data/screenshots.json'),
  registry: siteDir === site ? registryPath : path.resolve(siteDir, '../tools/media/screenshots/screenshots.registry.json'),
});

/** SHA-256 of a file (null when it does not exist), computed once per file state: every language build and every version checks the same files. */
const hashes = new Map();
function sha256Of(file) {
  let state;
  try {
    const stat = statSync(file);
    state = `${stat.size}:${stat.mtimeMs}`;
  } catch {
    return null;
  }
  const cached = hashes.get(file);
  if (cached?.state === state) return cached.hash;
  const hash = createHash('sha256').update(readFileSync(file)).digest('hex');
  hashes.set(file, {state, hash});
  return hash;
}

/** True when the file below docs-site/screenshots exists and has the registered content. */
const isVerified = (siteDir, file, sha256) => sha256Of(path.join(siteDir, 'screenshots', file)) === sha256;

// Keep an entry for each expected theme, even while one of a pair awaits capture (null): <Screenshot> shows the light capture in the
// dark site theme while the dark one is not available (src/components/screenshotThemes.ts).
//
// The images are content-addressed (docs-versions.cjs, servedPath): `src` of a variant is where the site serves it, and `available`
// lists {from: file below docs-site/screenshots, to: path in the build output}, once per distinct content. The development server serves
// docs-site/screenshots as it is, so with `source` a variant's src is the file itself (img/docs/<name>.<lang>.<theme>.webp).
function readScreenshots(locale, siteDir = site, source = false) {
  const {registry: registryFile, metadata: metadataFile} = paths(siteDir);
  const registry = JSON.parse(readFileSync(registryFile, 'utf8'));
  const metadata = JSON.parse(readFileSync(metadataFile, 'utf8'));
  const data = {};
  const available = new Map();
  const themes = {};
  let total = 0;
  for (const {id, variants} of registry.shots) {
    const languages = data[id] = {};
    for (const [key, record] of Object.entries(variants)) {
      const [language, theme] = key.split('.');
      if (locale && language !== locale) continue;
      total++;
      const counts = themes[theme] ??= {total: 0, available: 0};
      counts.total++;
      const byTheme = languages[language] ??= {};
      byTheme[theme] = null;
      const variant = metadata[id]?.[language]?.[theme];
      if (record.status !== 'valid' || !variant || variant.src !== record.file) continue;
      if (!isVerified(siteDir, record.file, record.sha256)) continue;
      const to = servedPath(record.sha256);
      byTheme[theme] = {...variant, src: source ? record.file : to};
      counts.available++;
      available.set(to, record.file);
    }
  }
  return {data, available: [...available].map(([to, from]) => ({from, to})), total, themes};
}

/**
 * What the pages show now, for a version that is being cut (scripts/docs-version.mjs): every language and theme with its content hash
 * and the numbers the page layout needs; null for a variant that is not available (the page then shows the "being prepared" notice).
 * Needs the screenshots fetched (npm run fetch-screenshots).
 */
function snapshotScreenshots(siteDir = site) {
  const {registry: registryFile, metadata: metadataFile} = paths(siteDir);
  const registry = JSON.parse(readFileSync(registryFile, 'utf8'));
  const metadata = JSON.parse(readFileSync(metadataFile, 'utf8'));
  const shots = {};
  let available = 0;
  let total = 0;
  for (const {id, variants} of registry.shots) {
    const languages = shots[id] = {};
    for (const [key, record] of Object.entries(variants)) {
      const [language, theme] = key.split('.');
      total++;
      const byTheme = languages[language] ??= {};
      byTheme[theme] = null;
      const variant = metadata[id]?.[language]?.[theme];
      if (record.status !== 'valid' || !variant || variant.src !== record.file) continue;
      if (!isVerified(siteDir, record.file, record.sha256)) continue;
      const {src, ...layout} = variant;
      byTheme[theme] = {sha256: record.sha256, file: record.file, ...layout};
      available++;
    }
  }
  return {shots, available, total};
}

/**
 * The screenshots of a cut version for one language (all languages without `locale`), in the shape of readScreenshots. An image is
 * taken from the current images when their content is the same, else from the copy fetched for the version
 * (scripts/fetch-version-screenshots.mjs). `missing` counts the variants whose image is not there: their pages show the notice.
 */
function readVersionScreenshots(name, locale, siteDir = site, source = false) {
  const manifest = JSON.parse(readFileSync(screenshotManifestFile(siteDir, name), 'utf8'));
  const {registry: registryFile} = paths(siteDir);
  const current = new Map();
  if (existsSync(registryFile)) {
    const registry = JSON.parse(readFileSync(registryFile, 'utf8'));
    for (const {variants} of registry.shots) {
      for (const record of Object.values(variants)) if (record.status === 'valid' && record.sha256) current.set(record.sha256, record.file);
    }
  }
  const data = {};
  const available = new Map();
  let total = 0;
  let missing = 0;
  for (const [id, languages] of Object.entries(manifest.shots)) {
    const result = data[id] = {};
    for (const [language, themes] of Object.entries(languages)) {
      if (locale && language !== locale) continue;
      const byTheme = result[language] = {};
      for (const [theme, entry] of Object.entries(themes)) {
        byTheme[theme] = null;
        if (!entry) continue;
        total++;
        const {sha256, file: _file, ...layout} = entry;
        const fromCurrent = current.get(sha256);
        const from = fromCurrent && isVerified(siteDir, fromCurrent, sha256) ? fromCurrent : versionImagePath(sha256);
        if (!isVerified(siteDir, from, sha256)) {
          missing++;
          continue;
        }
        const to = servedPath(sha256);
        byTheme[theme] = {...layout, src: source ? from : to};
        available.set(to, from);
      }
    }
  }
  return {data, available: [...available].map(([to, from]) => ({from, to})), total, missing};
}

module.exports = {readScreenshots, snapshotScreenshots, readVersionScreenshots, metadataPath, registryPath};
