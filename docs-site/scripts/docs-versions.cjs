// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
'use strict';
/*
 * The versions of the documentation (docs-site/README.md, "Versions"): Docusaurus' native versioning, one version per minor release
 * of the product ("0.9" for 0.9.0, 0.9.0-beta.7 and 0.9.3), and "Next" (Docusaurus' `current`) for main.
 *
 *   versions.json                              the version names, newest first (the first one is the latest release)
 *   versioned_docs/version-<name>/             the English pages of the version
 *   versioned_sidebars/version-<name>-sidebars.json
 *   i18n/<code>/docusaurus-plugin-content-docs/version-<name>/ and version-<name>.json   the translations
 *   versioned_screenshots/version-<name>.json  the screenshots the pages showed when the version was cut (see below)
 *
 * Screenshots are content-addressed: the site serves every image once, as img/docs/<first 16 hex digits of its SHA-256>.webp, whatever
 * the number of versions and languages that show it. A version therefore costs only the images that differ from every other version.
 * The images of a version that no longer match the current ones come from the branch docs-screenshots at the tag
 * docs-screenshots-<name> (scripts/fetch-version-screenshots.mjs).
 *
 * This module has no dependencies (CommonJS: docusaurus.config.ts, the screenshot plugin and the scripts share it).
 */
const fs = require('node:fs');
const path = require('node:path');

/** The nine languages of the site (the same list as release-notes.cjs; tests/docs-versions.test.mjs compares them). */
const LOCALES = ['en', 'de', 'fr', 'es', 'it', 'pt', 'tr', 'el', 'ar'];

const RELEASE = /^(\d+)\.(\d+)\.(\d+)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z.-]+)?$/;
const VERSION_NAME = /^\d+\.\d+$/;

/** The version name of a release: "0.9.0-beta.7" and "0.9.3" are "0.9". Throws for anything that is not X.Y.Z[-pre][+build]. */
function versionNameOf(release) {
  const match = RELEASE.exec(String(release).trim().replace(/^v/, ''));
  if (!match) throw new Error(`"${release}" is not a release version (X.Y.Z or X.Y.Z-pre).`);
  return `${Number(match[1])}.${Number(match[2])}`;
}

/** Newest first: 0.10 before 0.9. */
function compareVersionNames(a, b) {
  const [a1, a2] = a.split('.').map(Number);
  const [b1, b2] = b.split('.').map(Number);
  return b1 - a1 || b2 - a2;
}

const versionsFile = siteDir => path.join(siteDir, 'versions.json');
const docsDir = (siteDir, name) => path.join(siteDir, 'versioned_docs', `version-${name}`);
const sidebarFile = (siteDir, name) => path.join(siteDir, 'versioned_sidebars', `version-${name}-sidebars.json`);
const localeDocsDir = (siteDir, locale, name) =>
  path.join(siteDir, 'i18n', locale, 'docusaurus-plugin-content-docs', name === 'current' ? 'current' : `version-${name}`);
const localeLabelsFile = (siteDir, locale, name) =>
  path.join(siteDir, 'i18n', locale, 'docusaurus-plugin-content-docs', name === 'current' ? 'current.json' : `version-${name}.json`);
const screenshotManifestFile = (siteDir, name) => path.join(siteDir, 'versioned_screenshots', `version-${name}.json`);

/** The cut versions, newest first (none before the first release is cut). */
function readVersions(siteDir) {
  const file = versionsFile(siteDir);
  if (!fs.existsSync(file)) return [];
  const names = JSON.parse(fs.readFileSync(file, 'utf8'));
  if (!Array.isArray(names) || !names.every(name => typeof name === 'string' && VERSION_NAME.test(name))) {
    throw new Error(`${file} must be a JSON array of version names such as "0.9".`);
  }
  return names;
}

function withVersion(names, name) {
  return [...new Set([...names, name])].sort(compareVersionNames);
}

function writeVersions(siteDir, names) {
  fs.writeFileSync(versionsFile(siteDir), JSON.stringify(names, null, 2) + '\n', 'utf8');
}

/**
 * The options of the docs plugin that follow from the cut versions (docusaurus.config.ts): the latest release is the unprefixed
 * /docs, older ones are /docs/<name>, main is /docs/next. Without a cut version the site is unversioned (/docs is main), as before.
 * DOCS_ONLY_VERSIONS (comma-separated names, "current" for Next) builds only those, the lever when the site grows too big for GitHub
 * Pages (docs-site/README.md, "Versions").
 */
function docsVersionOptions(siteDir, env = process.env) {
  const names = readVersions(siteDir);
  if (names.length === 0) return {};
  const options = {lastVersion: names[0]};
  const only = (env.DOCS_ONLY_VERSIONS ?? '').split(',').map(s => s.trim()).filter(Boolean);
  if (only.length > 0) {
    const unknown = only.filter(name => name !== 'current' && !names.includes(name));
    if (unknown.length > 0) throw new Error(`DOCS_ONLY_VERSIONS names unknown versions: ${unknown.join(', ')} (known: current, ${names.join(', ')}).`);
    options.onlyIncludeVersions = only;
    // The latest version must stay in the build: the unprefixed /docs links of the site lead to it.
    if (!only.includes(names[0])) options.onlyIncludeVersions = [names[0], ...only];
  }
  return options;
}

/** The route of every built version below docs/ ('' for the latest): [{name, path, last}], Next included once versions exist. */
function versionRoutes(siteDir, env = process.env) {
  const names = readVersions(siteDir);
  if (names.length === 0) return [{name: 'current', path: '', last: true}];
  const options = docsVersionOptions(siteDir, env);
  const included = options.onlyIncludeVersions ?? ['current', ...names];
  return ['current', ...names]
    .filter(name => included.includes(name))
    .map(name => ({name, path: name === names[0] ? '' : name === 'current' ? 'next' : name, last: name === names[0]}));
}

/** Where the site serves an image of the given content: shared by every version and language that shows it. */
function servedPath(sha256) {
  if (!/^[0-9a-f]{64}$/.test(sha256)) throw new Error(`Not a SHA-256: ${sha256}`);
  return `img/docs/${sha256.slice(0, 16)}.webp`;
}

/** Where the fetched image of a cut version is kept below docs-site/screenshots when the current branch no longer has that content. */
function versionImagePath(sha256) {
  return `versions/${sha256.slice(0, 16)}.webp`;
}

/** The Git tag of the docs-screenshots branch that keeps the images of a version reachable. */
const screenshotsTag = name => `docs-screenshots-${name}`;

/** The problems of the version files in a site folder (empty: consistent). The release step and CI run this. */
function checkVersions(siteDir) {
  const problems = [];
  let names;
  try {
    names = readVersions(siteDir);
  } catch (error) {
    return [error.message];
  }
  if (new Set(names).size !== names.length) problems.push('versions.json lists a version twice.');
  if (names.join() !== [...names].sort(compareVersionNames).join()) problems.push('versions.json is not sorted newest first.');
  for (const name of names) {
    const need = [docsDir(siteDir, name), sidebarFile(siteDir, name), screenshotManifestFile(siteDir, name)];
    for (const locale of LOCALES) {
      if (locale === 'en') continue;
      need.push(localeLabelsFile(siteDir, locale, name));
    }
    for (const item of need) if (!fs.existsSync(item)) problems.push(`Version ${name}: missing ${path.relative(siteDir, item)}.`);
  }
  // A folder of a version that versions.json does not list would be ignored by Docusaurus and silently go stale.
  const listed = new Set(names);
  const stray = (dir, pattern) => {
    if (!fs.existsSync(dir)) return;
    for (const entry of fs.readdirSync(dir)) {
      const match = pattern.exec(entry);
      if (match && !listed.has(match[1])) problems.push(`${path.relative(siteDir, path.join(dir, entry))} is not listed in versions.json.`);
    }
  };
  stray(path.join(siteDir, 'versioned_docs'), /^version-(.+)$/);
  stray(path.join(siteDir, 'versioned_sidebars'), /^version-(.+)-sidebars\.json$/);
  stray(path.join(siteDir, 'versioned_screenshots'), /^version-(.+)\.json$/);
  return problems;
}

module.exports = {
  LOCALES,
  VERSION_NAME,
  versionNameOf,
  compareVersionNames,
  versionsFile,
  docsDir,
  sidebarFile,
  localeDocsDir,
  localeLabelsFile,
  screenshotManifestFile,
  readVersions,
  withVersion,
  writeVersions,
  docsVersionOptions,
  versionRoutes,
  servedPath,
  versionImagePath,
  screenshotsTag,
  checkVersions,
};
