#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Puts the images of a run of .github/workflows/docs-screenshots.yml into a local clone of the images repository, on its branch work
// (the generator's working set): one commit per language (docs-site/README.md, "Screenshots").
//
//   node scripts/docs-images/publish-run-images.mjs --run <run id> --repo <clone, on the branch work> [--source-repo <owner/name>]
//   node scripts/docs-images/publish-run-images.mjs --images <dir> --repo <clone>      an artifact that is already downloaded
//
// Downloads the artifact docs-screenshots-images with `gh run download` (kept for 7 days) and checks every image against its manifest
// (path, SHA-256) before the clone is touched. Nothing is pushed: the script prints the command. The registry and the site metadata of
// the run are another artifact (docs-screenshots-registry) and go into main with a pull request.
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {copyFileSync, existsSync, lstatSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {parseArgs} from 'node:util';
import {ALLOWED} from './release-images.mjs';

export const BRANCH = 'work';
const ARTIFACT = 'docs-screenshots-images';
const IMAGE = /^img\/docs\/[a-z0-9-]+\/[a-z0-9-]+\.([a-z]{2})\.(?:light|dark)\.webp$/;

/** The manifest of a downloaded artifact, with every image checked: {run, commit, images: Map(language → files)}. */
export function readManifest(folder) {
  const file = path.join(folder, 'manifest.json');
  if (!existsSync(file)) throw new Error(`${folder} has no manifest.json: not the artifact ${ARTIFACT}.`);
  const manifest = JSON.parse(readFileSync(file, 'utf8'));
  if (!/^\d*$/.test(manifest.run) || !/^[0-9a-f]*$/.test(manifest.commit)) throw new Error('manifest.json: the run or the commit is not valid.');
  const images = new Map();
  for (const [language, entries] of Object.entries(manifest.images)) {
    for (const {file: name, sha256} of entries) {
      if (IMAGE.exec(name)?.[1] !== language) throw new Error(`manifest.json: ${JSON.stringify(name)} is not an image of the language ${JSON.stringify(language)}.`);
      const source = path.join(folder, name);
      if (!existsSync(source) || !lstatSync(source).isFile()) throw new Error(`${name}: in the manifest, not in the artifact.`);
      if (createHash('sha256').update(readFileSync(source)).digest('hex') !== sha256) throw new Error(`${name}: another image than the manifest's.`);
    }
    images.set(language, entries.map(entry => entry.file));
  }
  return {run: manifest.run, commit: manifest.commit, images};
}

/** Commits the images of `folder` in the clone `repo`; returns the number of commits. */
export function publish({folder, repo, log = console.log}) {
  const run = (args, options) => spawnSync('git', args, {cwd: repo, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024, ...options});
  const git = (args, options) => {
    const result = run(args, options);
    if (result.status !== 0) throw new Error(`git ${args[0]} failed: ${(result.stderr || result.stdout || result.error?.message || '').trim()}`);
    return result.stdout;
  };
  const {run: id, commit, images} = readManifest(folder);
  if (!existsSync(path.join(repo, '.git'))) throw new Error(`${repo} is not the top of a Git clone.`);
  const branch = git(['branch', '--show-current']).trim();
  if (branch !== BRANCH) throw new Error(`${repo} is on ${branch || 'no branch'}, not on ${BRANCH}: git -C "${repo}" switch ${BRANCH}`);
  if (git(['status', '--porcelain']).trim()) throw new Error(`${repo} has uncommitted changes.`);
  const foreign = readdirSync(repo).filter(name => !ALLOWED.has(name));
  if (foreign.length > 0) throw new Error(`The images repository holds only pictures and their license, found: ${foreign.join(', ')}.`);
  if (git(['remote']).split(/\s+/).includes('origin')) {
    git(['fetch', '--quiet', '--no-tags', 'origin', BRANCH]);
    if (run(['merge-base', '--is-ancestor', 'FETCH_HEAD', 'HEAD']).status !== 0) {
      throw new Error(`${repo} is behind origin/${BRANCH}: git -C "${repo}" pull --ff-only origin ${BRANCH}`);
    }
  }

  let commits = 0;
  for (const [language, files] of images) {
    for (const file of files) {
      const target = path.join(repo, file);
      mkdirSync(path.dirname(target), {recursive: true});
      copyFileSync(path.join(folder, file), target);
    }
    if (files.length > 0) {
      const listed = ['--pathspec-from-file=-', '--pathspec-file-nul'];
      // Out of the index first: Git takes a file of the same size and the same second for unchanged and would leave the new image out.
      git(['rm', '--quiet', '--cached', '--ignore-unmatch', ...listed], {input: files.join('\0')});
      git(['add', ...listed], {input: files.join('\0')});
    }
    const changed = git(['diff', '--cached', '--name-only', '-z']).split('\0').filter(Boolean).length;
    if (changed === 0) {
      log(`${language}: no image changed`);
      continue;
    }
    git(['commit', '--quiet', '-m', `Documentation screenshots (${language})${id && ` from run ${id}`}${commit && ` of ${commit}`}`]);
    commits++;
    log(`${language}: ${changed} images`);
  }
  if (commits === 0) log('Nothing to publish: the clone has every image of the run.');
  else {
    log(`${commits} commit(s) in ${repo}. Publish them with:`);
    log(`  git -C "${repo}" push origin ${BRANCH}`);
  }
  return commits;
}

function download(id, sourceRepo, folder) {
  if (!/^\d+$/.test(id)) throw new Error('--run: the number of the run (gh run list --workflow docs-screenshots.yml).');
  if (!/^[\w.-]+\/[\w.-]+$/.test(sourceRepo)) throw new Error('--source-repo: use <owner>/<name>.');
  const result = spawnSync('gh', ['run', 'download', id, '--repo', sourceRepo, '--name', ARTIFACT, '--dir', folder], {stdio: ['ignore', 'inherit', 'inherit']});
  if (result.status !== 0) throw new Error(`gh run download failed${result.error ? `: ${result.error.message}` : ''} (the artifact ${ARTIFACT} is kept for 7 days).`);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  let temporary = null;
  try {
    const {values} = parseArgs({options: {run: {type: 'string'}, images: {type: 'string'}, repo: {type: 'string'}, 'source-repo': {type: 'string', default: 'context-index/ContextIndex'}}});
    if (!values.repo || !values.run === !values.images) {
      throw new Error('Usage: node scripts/docs-images/publish-run-images.mjs (--run <run id> [--source-repo <owner/name>] | --images <dir>) --repo <clone of the images repository>');
    }
    if (values.run) {
      temporary = mkdtempSync(path.join(tmpdir(), 'ci-docs-run-images-'));
      download(values.run, values['source-repo'], temporary);
    }
    publish({folder: temporary ?? path.resolve(values.images), repo: path.resolve(values.repo)});
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  } finally {
    if (temporary) rmSync(temporary, {recursive: true, force: true});
  }
}
