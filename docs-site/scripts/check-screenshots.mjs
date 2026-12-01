#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// Runs before `npm run build` (prebuild): every image that src/data/screenshots.json lists must be in docs-site/screenshots/img/docs
// (fetched from the branch docs-screenshots with `npm run fetch-screenshots`), and every screenshot must have its English light image
// (the fallback of every language; the screenshots of the Dark Mode page also their English dark one). Other languages may lack a screenshot: their pages show the English image then. Prints the
// count per language. Exit code 1 on a missing image.
import {existsSync, readFileSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const root = path.join(site, 'screenshots');
const data = JSON.parse(readFileSync(path.join(site, 'src', 'data', 'screenshots.json'), 'utf8'));

if (!existsSync(path.join(root, 'img', 'docs'))) {
  console.error(
    'The screenshots are missing: docs-site/screenshots/img/docs does not exist.\n' +
      'Fetch them from the branch docs-screenshots first: npm run fetch-screenshots (docs-site/README.md, "Screenshots").',
  );
  process.exit(1);
}

const problems = [];
const perLanguage = {};
for (const [name, languages] of Object.entries(data)) {
  // ContextIndex has a light theme only: every screenshot needs its English light image; only the Dark Mode plugin's page
  // (dark-mode/*) also has dark variants, and needs the English dark one too.
  for (const theme of name.startsWith('dark-mode/') ? ['light', 'dark'] : ['light']) {
    if (!languages.en?.[theme]) problems.push(`${name}: no English ${theme} image in screenshots.json (the fallback of every language)`);
  }
  for (const [language, themes] of Object.entries(languages)) {
    for (const [theme, variant] of Object.entries(themes)) {
      if (!existsSync(path.join(root, variant.src))) problems.push(`${name} (${language}, ${theme}): ${variant.src} is not in docs-site/screenshots`);
      else perLanguage[language] = (perLanguage[language] ?? 0) + 1;
    }
  }
}

console.log(
  `Screenshots: ${Object.keys(data).length} names; images per language: ` +
    Object.entries(perLanguage)
      .sort(([a], [b]) => a.localeCompare(b))
      .map(([language, count]) => `${language} ${count}`)
      .join(', '),
);
if (problems.length > 0) {
  console.error(
    `${problems.length} screenshot problem(s):\n  ${problems.slice(0, 50).join('\n  ')}` +
      (problems.length > 50 ? `\n  … and ${problems.length - 50} more` : '') +
      '\nFetch the current images (npm run fetch-screenshots) or run the screenshot generator (tools/showcase --scenario docs).',
  );
  process.exit(1);
}
