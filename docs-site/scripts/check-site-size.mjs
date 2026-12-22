#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Keeps the GitHub Pages artefact below its limit (1 GB) as versions of the documentation accumulate. Runs after every build
// (npm run build → postbuild) and prints where the bytes are: the pages, scripts and search index of each language and version.
// The screenshots are not part of the site (docs-images.config.json): a screenshot in the build fails the check.
//
//   node scripts/check-site-size.mjs [<build folder>]      DOCS_MAX_SITE_MB (default 950) fails the build above it; the
//                                                           warning starts at 85 % of it
//
// What to do when it fails (docs-site/README.md, "Versions"): build fewer versions (DOCS_ONLY_VERSIONS, for example without the oldest
// one, which stays reachable in the repository's history).
import {readdirSync, statSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const build = path.resolve(process.argv[2] ?? path.join(site, 'build'));
const limitMb = Number(process.env.DOCS_MAX_SITE_MB ?? 950);

/** The group that must stay empty. */
export const SCREENSHOTS = 'screenshots (must not be in the site)';

/** Bytes of every file below a folder, grouped by `group(relative path)`. */
export function measure(root, group) {
  const sizes = new Map();
  let files = 0;
  const walk = dir => {
    for (const entry of readdirSync(dir, {withFileTypes: true})) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) {
        walk(full);
        continue;
      }
      const key = group(path.relative(root, full).split(path.sep).join('/'));
      sizes.set(key, (sizes.get(key) ?? 0) + statSync(full).size);
      files++;
    }
  };
  walk(root);
  return {sizes, files, total: [...sizes.values()].reduce((a, b) => a + b, 0)};
}

/** The part of the site a file belongs to: a language, and below a language the version it documents. */
export function groupOf(relative) {
  if (/^(?:[a-z]{2}\/)?img\/docs\//.test(relative)) return SCREENSHOTS;
  const parts = relative.split('/');
  const locale = /^[a-z]{2}$/.test(parts[0]) && parts[1] !== undefined ? `${parts[0]}/` : '';
  const rest = locale ? parts.slice(1) : parts;
  if (rest[0] === 'docs' && /^(next|\d+\.\d+)$/.test(rest[1] ?? '')) return `${locale}docs/${rest[1]}`;
  if (rest[0] === 'docs') return `${locale}docs (latest)`;
  return `${locale || 'en/'}other`;
}

const MB = 1024 * 1024;

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  let result;
  try {
    result = measure(build, groupOf);
  } catch (error) {
    console.error(`Cannot read ${build}: ${error.message}`);
    process.exit(1);
  }
  const rows = [...result.sizes].sort((a, b) => b[1] - a[1]);
  console.log(`Site size: ${(result.total / MB).toFixed(0)} MB in ${result.files} files (limit ${limitMb} MB).`);
  for (const [name, bytes] of rows.slice(0, 12)) console.log(`  ${(bytes / MB).toFixed(1).padStart(8)} MB  ${name}`);
  if (result.sizes.has(SCREENSHOTS)) {
    console.error('The build contains screenshots (img/docs). They belong to the images repository and are linked there (docs-images.config.json).');
    process.exit(1);
  }
  if (result.total / MB > limitMb) {
    console.error(`The site is larger than ${limitMb} MB, the limit of the GitHub Pages artefact. Build fewer versions (DOCS_ONLY_VERSIONS).`);
    process.exit(1);
  }
  if (result.total / MB > limitMb * 0.85) console.warn(`Warning: the site uses ${(100 * result.total / MB / limitMb).toFixed(0)} % of its size budget.`);
}
