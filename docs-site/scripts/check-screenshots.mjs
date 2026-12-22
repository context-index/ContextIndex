#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Prints, before every build, how many screenshots each version of the documentation shows and from which tag of the images repository.
// scripts/check-docs-images.mjs (at the top of the repository) checks the pages and the images themselves.
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import screenshots from './current-screenshots.cjs';
import versions from './docs-versions.cjs';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const {repository, tags} = screenshots.readImagesConfig(site);
for (const version of ['current', ...versions.readVersions(site)]) {
  const {available, total, themes} = screenshots.countScreenshots(version, site);
  const perTheme = Object.entries(themes).map(([theme, counts]) => `${theme} ${counts.available}`).join(', ');
  console.log(`Screenshots of ${version}: ${available} of ${total} ready (${perTheme}), from ${repository}, tag ${tags[version]}.`);
}
