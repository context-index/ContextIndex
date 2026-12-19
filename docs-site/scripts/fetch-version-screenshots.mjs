#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Fetches the screenshots that cut versions of the documentation show and the current images no longer have (docs-site/README.md,
// "Versions"). Run it after `npm run fetch-screenshots` (which writes docs-site/screenshots/img/docs); the site build finds the images
// in docs-site/screenshots/versions/<first 16 hex digits of the SHA-256>.webp and serves each distinct content once.
//
//   node scripts/fetch-version-screenshots.mjs [--strict] [--remote origin]
//
// Per version, the images come from the tag docs-screenshots-<version> of the branch docs-screenshots (the commit of the cut is the
// fallback). Only images whose content differs from the current ones are taken: a version costs nothing for the screenshots that did
// not change. --strict (CI) fails when an image cannot be found; without it the pages show their "being prepared" notice instead.
// GIT_FETCH_TOKEN (CI): a token that may read the repository, for the fetch of the tags.
import {spawnSync} from 'node:child_process';
import {existsSync, mkdirSync, readFileSync, writeFileSync} from 'node:fs';
import {createHash} from 'node:crypto';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import versions from './docs-versions.cjs';
import screenshots from './current-screenshots.cjs';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const args = process.argv.slice(2);
const strict = args.includes('--strict');
const remoteIndex = args.indexOf('--remote');
const remote = remoteIndex >= 0 ? args[remoteIndex + 1] : 'origin';

// CI reads this public repository with the workflow's token (the checkout keeps no credentials); the token goes into the environment of
// git, never into its command line or the output.
const env = {...process.env};
if (process.env.GIT_FETCH_TOKEN) {
  env.GIT_CONFIG_COUNT = '1';
  env.GIT_CONFIG_KEY_0 = 'http.https://github.com/.extraheader';
  env.GIT_CONFIG_VALUE_0 = `AUTHORIZATION: basic ${Buffer.from(`x-access-token:${process.env.GIT_FETCH_TOKEN}`).toString('base64')}`;
}

function git(gitArgs, {allowFailure = true, binary = false} = {}) {
  const result = spawnSync('git', gitArgs, {cwd: site, env, encoding: binary ? 'buffer' : 'utf8', maxBuffer: 256 * 1024 * 1024});
  if (result.status !== 0) {
    if (allowFailure) return null;
    throw new Error(`git ${gitArgs.join(' ')} failed: ${result.stderr}`);
  }
  return result.stdout;
}

const hasCommit = ref => git(['rev-parse', '--verify', '--quiet', `${ref}^{commit}`]) !== null;

/** A ref that holds the images of a version: its tag (fetched from the remote when needed), else the commit recorded at the cut. */
function refFor(name, manifest) {
  const tag = versions.screenshotsTag(name);
  git(['fetch', '--no-tags', '--depth', '1', remote, `+refs/tags/${tag}:refs/tags/${tag}`]);
  if (hasCommit(`refs/tags/${tag}`)) return `refs/tags/${tag}`;
  const commit = manifest.screenshotsCommit;
  if (commit) {
    if (!hasCommit(commit)) git(['fetch', '--no-tags', '--depth', '1', remote, commit]);
    if (hasCommit(commit)) return commit;
  }
  return null;
}

let missing = 0;
let fetched = 0;
for (const name of versions.readVersions(site)) {
  const manifest = JSON.parse(readFileSync(versions.screenshotManifestFile(site, name), 'utf8'));
  // What the current images already provide or an earlier run fetched needs no fetch: readVersionScreenshots reports what is left.
  const before = screenshots.readVersionScreenshots(name);
  const have = new Set(before.available.map(item => item.to));
  const wanted = new Map();
  for (const languages of Object.values(manifest.shots)) {
    for (const themes of Object.values(languages)) {
      for (const entry of Object.values(themes)) {
        if (entry && !have.has(versions.servedPath(entry.sha256))) wanted.set(entry.sha256, entry.file);
      }
    }
  }
  if (wanted.size === 0) {
    console.log(`Version ${name}: all ${before.total} screenshots are available.`);
    continue;
  }
  const ref = refFor(name, manifest);
  if (!ref) {
    console.log(`Version ${name}: no tag ${versions.screenshotsTag(name)} and no usable commit; ${wanted.size} images cannot be fetched.`);
    missing += wanted.size;
    continue;
  }
  let got = 0;
  for (const [sha256, file] of wanted) {
    const content = git(['show', `${ref}:${file}`], {binary: true});
    if (!content || createHash('sha256').update(content).digest('hex') !== sha256) {
      console.log(`Version ${name}: ${file} is not in ${ref} with the recorded content.`);
      missing++;
      continue;
    }
    const target = path.join(site, 'screenshots', versions.versionImagePath(sha256));
    mkdirSync(path.dirname(target), {recursive: true});
    if (!existsSync(target)) writeFileSync(target, content);
    got++;
  }
  fetched += got;
  console.log(`Version ${name}: fetched ${got} of ${wanted.size} images that changed since the cut (from ${ref}).`);
}
console.log(`${fetched} images fetched, ${missing} missing.`);
if (strict && missing > 0) process.exit(1);
