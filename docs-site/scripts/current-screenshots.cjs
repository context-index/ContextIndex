// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
const {createHash} = require('node:crypto');
const {existsSync, readFileSync} = require('node:fs');
const path = require('node:path');

const site = path.resolve(__dirname, '..');
const metadataPath = path.join(site, 'src/data/screenshots.json');
const registryPath = path.resolve(site, '../tools/media/screenshots/screenshots.registry.json');

// Keep an entry for each expected theme, even while one of a pair awaits capture (null): <Screenshot> shows the light capture in the
// dark site theme while the dark one is not available (src/components/screenshotThemes.ts).
function readScreenshots(locale) {
  const registry = JSON.parse(readFileSync(registryPath, 'utf8'));
  const metadata = JSON.parse(readFileSync(metadataPath, 'utf8'));
  const data = {};
  const available = [];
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
      const file = path.join(site, 'screenshots', record.file);
      if (!existsSync(file) || createHash('sha256').update(readFileSync(file)).digest('hex') !== record.sha256) continue;
      byTheme[theme] = variant;
      counts.available++;
      available.push(record.file);
    }
  }
  return {data, available, total, themes};
}

module.exports = {readScreenshots, metadataPath, registryPath};
