// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Which screenshots the pages show, from the registry and the site metadata alone: the images themselves are not needed. They are in a
// repository of their own and the pages link them there (docs-images.config.json, src/components/imageUrl.ts).
const {readFileSync} = require('node:fs');
const path = require('node:path');
const {screenshotManifestFile} = require('./docs-versions.cjs');

const site = path.resolve(__dirname, '..');
const metadataFile = siteDir => path.join(siteDir, 'src/data/screenshots.json');
const registryFile = siteDir => path.resolve(siteDir, '../tools/media/screenshots/screenshots.registry.json');
const imagesConfigFile = siteDir => path.join(siteDir, 'docs-images.config.json');

const readJson = file => JSON.parse(readFileSync(file, 'utf8'));
const readImagesConfig = (siteDir = site) => readJson(imagesConfigFile(siteDir));

/**
 * Every registered variant with what the page needs of it: {id, language, theme, status, image}. `image` is {file, sha256, width, height,
 * kind, marks}, or null while the variant has no current capture (missing, outdated, or the metadata is for another file): the page then
 * shows its notice, and in the dark theme the light capture (src/components/screenshotThemes.ts).
 */
function* registeredVariants(siteDir) {
  const metadata = readJson(metadataFile(siteDir));
  for (const {id, variants} of readJson(registryFile(siteDir)).shots) {
    for (const [key, record] of Object.entries(variants)) {
      const [language, theme] = key.split('.');
      const variant = metadata[id]?.[language]?.[theme];
      const usable = record.status === 'valid' && variant && variant.src === record.file;
      const {src: _src, ...layout} = variant ?? {};
      yield {id, language, theme, status: record.status, image: usable ? {sha256: record.sha256, file: record.file, ...layout} : null};
    }
  }
}

/** The variants a cut version shows, in the same shape (versioned_screenshots/version-<name>.json). */
function* versionVariants(siteDir, name) {
  for (const [id, languages] of Object.entries(readJson(screenshotManifestFile(siteDir, name)).shots)) {
    for (const [language, themes] of Object.entries(languages)) {
      for (const [theme, image] of Object.entries(themes)) yield {id, language, theme, status: image ? 'valid' : 'missing', image};
    }
  }
}

/** The variants of a version of the documentation: `current` (Next) or a cut version. */
const variantsOf = (version, siteDir = site) => (version === 'current' ? registeredVariants(siteDir) : versionVariants(siteDir, version));

/**
 * What <Screenshot> reads, for one language: name → language → theme → {src, width, height, kind, marks} (null: no current capture), where
 * `src` is the image's path in the images repository. A name without any variant in the language stays, as an empty entry.
 */
function readScreenshots(version, locale, siteDir = site) {
  const data = {};
  for (const {id, language, theme, image} of variantsOf(version, siteDir)) {
    const languages = data[id] ??= {};
    if (locale && language !== locale) continue;
    const {sha256: _sha256, file: src, ...layout} = image ?? {};
    (languages[language] ??= {})[theme] = image && {src, ...layout};
  }
  return data;
}

/** How many variants have a current capture, in total and per theme. */
function countScreenshots(version, siteDir = site) {
  const themes = {};
  for (const {theme, image} of variantsOf(version, siteDir)) {
    const counts = themes[theme] ??= {total: 0, available: 0};
    counts.total++;
    if (image) counts.available++;
  }
  const sum = key => Object.values(themes).reduce((total, counts) => total + counts[key], 0);
  return {total: sum('total'), available: sum('available'), themes};
}

/** What the pages of main show now, for a version that is being cut (scripts/docs-version.mjs): the `shots` of its manifest. */
function snapshotScreenshots(siteDir = site) {
  const shots = {};
  for (const {id, language, theme, image} of registeredVariants(siteDir)) ((shots[id] ??= {})[language] ??= {})[theme] = image;
  const {available, total} = countScreenshots('current', siteDir);
  return {shots, available, total};
}

module.exports = {
  readImagesConfig,
  imagesConfigFile,
  variantsOf,
  readScreenshots,
  countScreenshots,
  snapshotScreenshots,
  metadataPath: metadataFile(site),
  registryPath: registryFile(site),
};
