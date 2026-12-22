// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Which screenshots the pages of the documentation ask for (<Screenshot name="…">). Used by scripts/check-docs-images.mjs (at the top of
// the repository) and scripts/check-built-images.mjs.
import {existsSync, readdirSync, readFileSync} from 'node:fs';
import path from 'node:path';
import versions from './docs-versions.cjs';

/** The folder of a version's pages in a language; `version` is `current` (Next) or a cut version. */
const pagesFolder = (site, version, locale) => {
  if (locale !== 'en') return versions.localeDocsDir(site, locale, version);
  return version === 'current' ? path.join(site, 'docs') : versions.docsDir(site, version);
};

/** The <Screenshot> elements of a page's source, without the examples in code: [{name, pending}]; `name` is null when it is not a literal. */
export function screenshotsOf(source) {
  const text = source.replace(/^(`{3,}|~{3,})[^]*?^\1\s*$/gm, '').replace(/`[^`\n]*`/g, '');
  return [...text.matchAll(/<Screenshot\b[^]*?\/>/g)].map(([element]) => ({
    name: /\sname="([^"]*)"/.exec(element)?.[1] ?? null,
    pending: /\spending(?=[\s/])/.test(element.replace(/"[^"]*"/g, '""')),
  }));
}

/** Every page of a version in a language that shows screenshots: [{file (relative to the site), page (path without extension), shots}]. */
export function pagesWithScreenshots(site, version, locale) {
  const folder = pagesFolder(site, version, locale);
  if (!existsSync(folder)) return [];
  const pages = [];
  for (const entry of readdirSync(folder, {recursive: true}).map(String).sort()) {
    if (!/\.mdx?$/.test(entry)) continue;
    const shots = screenshotsOf(readFileSync(path.join(folder, entry), 'utf8'));
    if (shots.length === 0) continue;
    const slashed = file => file.split(path.sep).join('/');
    pages.push({file: slashed(path.relative(site, path.join(folder, entry))), page: slashed(entry).replace(/\.mdx?$/, ''), shots});
  }
  return pages;
}
