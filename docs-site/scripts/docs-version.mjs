#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The release step of the versioned documentation (docs-site/README.md, "Versions"; docs/RELEASING.md).
//
//   node scripts/docs-version.mjs cut <X.Y.Z[-pre]>     cut the version of a release, or update it (a patch release of that minor)
//   node scripts/docs-version.mjs check                 verify that the version files are complete and consistent
//   node scripts/docs-version.mjs list                  the cut versions, newest first
//
// Options: --site <dir> (default: the docs-site folder of this script; use a copy to rehearse), --images-tag <tag> (the tag of the images
// repository with the images of this release; default: the one main shows, docs-images.config.json), --allow-missing-screenshots
// (rehearsals only: cut although no screenshot is valid), --dry-run.
//
// The version is the minor of the release: 0.9.0-beta.7, 0.9.0 and 0.9.3 are all "0.9". Cutting takes the pages as they are in this
// checkout, so run it on the commit that is being released (for a patch release of an older minor: on its release branch, not on main).
// It writes versions.json, versioned_docs/, versioned_sidebars/, the translations below i18n/<code>/docusaurus-plugin-content-docs/
// and versioned_screenshots/ (the captures the pages show), and sets the version's images tag in docs-images.config.json.
import {copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath, pathToFileURL} from 'node:url';
import screenshots from './current-screenshots.cjs';
import versions from './docs-versions.cjs';

const here = path.dirname(fileURLToPath(import.meta.url));

/** The generated release-notes page is not part of a snapshot: the build writes it into every version (scripts/release-notes.cjs). */
const GENERATED = 'release-notes.md';

/** The files below a folder (relative paths), without the generated release-notes page. */
function pageFiles(root) {
  const files = [];
  const walk = dir => {
    for (const entry of readdirSync(dir, {withFileTypes: true})) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) walk(full);
      else if (path.relative(root, full) !== GENERATED) files.push(path.relative(root, full));
    }
  };
  walk(root);
  return files;
}

/** Replaces the folder `to` with a copy of `from` (a dry run only counts); returns the number of files. */
function copyPages(from, to, dryRun) {
  if (!existsSync(from)) return 0;
  const files = pageFiles(from);
  if (dryRun) return files.length;
  rmSync(to, {recursive: true, force: true});
  for (const file of files) {
    mkdirSync(path.dirname(path.join(to, file)), {recursive: true});
    copyFileSync(path.join(from, file), path.join(to, file));
  }
  return files.length;
}

function args(argv) {
  const options = {flags: new Set(), values: {}, positional: []};
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (['--site', '--images-tag'].includes(arg)) options.values[arg.slice(2)] = argv[++i];
    else if (arg.startsWith('--')) options.flags.add(arg.slice(2));
    else options.positional.push(arg);
  }
  return options;
}

async function sidebars(site) {
  const module = await import(pathToFileURL(path.join(site, 'sidebars.ts')).href);
  return module.default;
}

export async function cut(site, release, {imagesTag, allowMissingScreenshots = false, dryRun = false, log = console.log} = {}) {
  const name = versions.versionNameOf(release);
  const known = versions.readVersions(site);
  const existed = known.includes(name);
  if (!existsSync(path.join(site, 'docs'))) throw new Error(`${path.join(site, 'docs')} does not exist.`);

  const snapshot = screenshots.snapshotScreenshots(site);
  if (snapshot.available === 0 && !allowMissingScreenshots) {
    throw new Error('No screenshot of the registry is valid: capture them first (rehearsals: --allow-missing-screenshots).');
  }
  const images = screenshots.readImagesConfig(site);
  const tags = {...images.tags, [name]: imagesTag ?? images.tags.current};
  const {imageBase} = await import('../src/components/imageUrl.ts');
  imageBase({...images, tags}, name); // a tag that cannot be used stops the cut before anything is written

  const pages = copyPages(path.join(site, 'docs'), versions.docsDir(site, name), dryRun);
  const translated = [];
  for (const locale of versions.LOCALES.filter(code => code !== 'en')) {
    const count = copyPages(versions.localeDocsDir(site, locale, 'current'), versions.localeDocsDir(site, locale, name), dryRun);
    translated.push(`${locale} ${count}`);
    // The labels of the sidebar categories (current.json) are translated per version; the version's own label is its name.
    const currentFile = versions.localeLabelsFile(site, locale, 'current');
    const labels = existsSync(currentFile) ? JSON.parse(readFileSync(currentFile, 'utf8')) : {};
    labels['version.label'] = {message: name, description: `The label for version ${name}`};
    if (!dryRun) writeFileSync(versions.localeLabelsFile(site, locale, name), JSON.stringify(labels, null, 2) + '\n', 'utf8');
  }

  const sidebarFile = versions.sidebarFile(site, name);
  const manifestFile = versions.screenshotManifestFile(site, name);
  if (!dryRun) {
    mkdirSync(path.dirname(sidebarFile), {recursive: true});
    writeFileSync(sidebarFile, JSON.stringify(await sidebars(site), null, 2) + '\n', 'utf8');
    mkdirSync(path.dirname(manifestFile), {recursive: true});
    writeFileSync(manifestFile, JSON.stringify({
      schema: 1,
      version: name,
      release: String(release).replace(/^v/, ''),
      shots: snapshot.shots,
    }, null, 1) + '\n', 'utf8');
    versions.writeVersions(site, versions.withVersion(known, name));
    writeFileSync(screenshots.imagesConfigFile(site), JSON.stringify({...images, tags}, null, 2) + '\n', 'utf8');
  }

  log(`${dryRun ? '[dry run] ' : ''}Documentation version ${name} ${existed ? 'updated' : 'cut'} for ${release}: ${pages} English files, translations (${translated.join(', ')}), ` +
    `${snapshot.available} of ${snapshot.total} screenshots.`);
  log(`Its images: tag ${tags[name]} of ${images.repository}. Check them: node scripts/check-docs-images.mjs --remote (at the top of the repository).`);
  return {name, existed, pages, screenshots: snapshot};
}

async function main() {
  const {flags, values, positional} = args(process.argv.slice(2));
  const site = path.resolve(values.site ?? path.join(here, '..'));
  const [command, release] = positional;
  if (command === 'cut' && release) {
    await cut(site, release, {imagesTag: values['images-tag'], allowMissingScreenshots: flags.has('allow-missing-screenshots'), dryRun: flags.has('dry-run')});
  } else if (command === 'check') {
    const problems = versions.checkVersions(site);
    for (const problem of problems) console.error(problem);
    if (problems.length > 0) process.exit(1);
    console.log(`Documentation versions consistent: ${versions.readVersions(site).join(', ') || 'none cut yet'}.`);
  } else if (command === 'list') {
    for (const name of versions.readVersions(site)) console.log(name);
  } else {
    console.error('Usage: node scripts/docs-version.mjs cut <X.Y.Z[-pre]> | check | list   [--site <dir>] [--images-tag <tag>] [--allow-missing-screenshots] [--dry-run]');
    process.exit(2);
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => {
    console.error(error.message);
    process.exit(1);
  });
}
