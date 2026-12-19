#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
import screenshots from './current-screenshots.cjs';
import versions from './docs-versions.cjs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';

const {available, total, themes} = screenshots.readScreenshots();
console.log(`Screenshots: ${available.length} ready, ${total - available.length} awaiting an updated capture.`);
for (const [theme, counts] of Object.entries(themes)) {
  console.log(`  ${theme}: ${counts.available} of ${counts.total} ready` + (theme === 'dark' ? ' (the light capture shows in the dark theme meanwhile)' : ''));
}

// The cut versions show the captures they had when they were cut; npm run fetch-version-screenshots brings the ones that changed since.
const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
for (const name of versions.readVersions(site)) {
  const version = screenshots.readVersionScreenshots(name);
  console.log(`Version ${name}: ${version.total - version.missing} of ${version.total} screenshots ready` +
    (version.missing > 0 ? `, ${version.missing} missing (npm run fetch-version-screenshots)` : '') + '.');
}
