#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Fetches the working set of the screenshot generator into docs-site/screenshots (ignored by Git): a shallow clone of the branch `work`
// of the images repository (docs-images.config.json), laid out as img/docs/<name>.<lang>.<theme>.webp. It is a repository of its own, so
// no image ever enters this one. Building the site does not need it: the pages link the published images. The development server shows
// the local images instead when the folder exists, and the screenshot generator writes its images there (commit them there).
//
//   node scripts/fetch-screenshots.mjs                 clones the working set, or updates the clone (about 1 GB the first time)
//
// Options: --branch <name> (default work; a tag of the images repository works too), --repo <url or folder> (default: the images
// repository at GitHub), --depth <n> (default 1), --target <dir> (default docs-site/screenshots). --worktree is accepted and changes
// nothing: the clone is what the generator needs.
//
// An existing clone is only fast-forwarded: commits that are not pushed yet and changed images stay; when both sides have new commits, the
// script stops and says so. docs-site/README.md ("Screenshots") explains the layout and the workflow.
import {spawnSync} from 'node:child_process';
import {existsSync, readdirSync, readFileSync, rmSync, statSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {parseArgs} from 'node:util';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

function git(cwd, ...args) {
  const result = spawnSync('git', args, {cwd, encoding: 'utf8'});
  if (result.status !== 0) throw new Error(`git ${args.join(' ')} failed:\n${(result.stderr || result.stdout || result.error?.message || '').trim()}`);
  return result.stdout.trim();
}

function countImages(dir) {
  const files = existsSync(dir) ? readdirSync(dir, {recursive: true}).map(String).filter(name => name.endsWith('.webp')) : [];
  return {count: files.length, bytes: files.reduce((sum, name) => sum + statSync(path.join(dir, name)).size, 0)};
}

/** Clones `branch` of `repo` into `target`, or fast-forwards the clone that is there. */
export function fetchScreenshots({repo, branch = 'work', depth = '1', target, log = console.log}) {
  const marker = path.join(target, '.git');
  if (existsSync(marker) && statSync(marker).isFile()) {
    throw new Error(`${target} is a worktree of this repository, from before the images moved to a repository of their own. Commit or ` +
      `copy what you still need, remove it (git worktree remove docs-site/screenshots) and run this again.`);
  }
  if (existsSync(marker)) {
    git(target, 'fetch', '--quiet', '--no-tags', 'origin', branch);
    try {
      git(target, 'merge', '--quiet', '--ff-only', 'FETCH_HEAD');
    } catch (error) {
      throw new Error(`${target} cannot be fast-forwarded to ${branch}: it has commits or changes of its own. Rebase or publish them, or ` +
        `delete the folder to start again.\n${error.message}`);
    }
    log(`${target}: up to date with ${branch} (${git(target, 'rev-parse', '--short', 'HEAD')}).`);
  } else {
    // An earlier copy without Git data is replaced.
    rmSync(target, {recursive: true, force: true});
    log(`Cloning ${branch} of ${repo} (about 1 GB) ...`);
    git(path.dirname(target), 'clone', '--quiet', '--depth', depth, '--single-branch', '--branch', branch, repo, target);
    log(`${target}: clone of ${branch} (${git(target, 'rev-parse', '--short', 'HEAD')}).`);
  }
  const images = path.join(target, 'img', 'docs');
  const {count, bytes} = countImages(images);
  log(`${count} screenshots, ${(bytes / 1024 / 1024).toFixed(1)} MB in ${images}.`);
  return count;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const {values} = parseArgs({options: {
      repo: {type: 'string'}, branch: {type: 'string'}, depth: {type: 'string'}, target: {type: 'string'}, worktree: {type: 'boolean'},
    }});
    const {repository} = JSON.parse(readFileSync(path.join(site, 'docs-images.config.json'), 'utf8'));
    fetchScreenshots({
      repo: values.repo ?? `https://github.com/${repository}.git`, branch: values.branch, depth: values.depth,
      target: path.resolve(values.target ?? path.join(site, 'screenshots')),
    });
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
