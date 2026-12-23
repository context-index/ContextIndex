#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Puts the screenshots of a release into a local clone of the images repository: one commit, one tag (docs-site/README.md, "Screenshots").
//
//   node scripts/docs-images/release-images.mjs --images <dir> --repo <clone> --tag docs-0.9.0-beta.7 [--template <dir>] [--allow-missing]
//
// The commit holds exactly the images that the versions with this tag show (docs-site/docs-images.config.json), each compared with its
// registered SHA-256; images of earlier tags that are no longer shown leave the working tree and stay reachable through their own tag.
// --template copies the files beside the images (README.md, license), for the first commit. --allow-missing: see check-docs-images.mjs.
// Nothing is pushed: the script prints the commands. A tag that exists, here or at origin, is never replaced.
import {spawnSync} from 'node:child_process';
import {copyFileSync, cpSync, existsSync, mkdirSync, readdirSync, rmSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {parseArgs} from 'node:util';
import {check} from '../check-docs-images.mjs';

/** All that the images repository may hold at its root: pictures and their license, no code. */
export const ALLOWED = new Set(['.git', '.gitattributes', 'README.md', 'LICENSE.md', 'LICENSES', 'REUSE.toml', 'img']);

export function release({source, images, repo, tag, template, allowMissing = false, log = console.log}) {
  const git = (...args) => {
    const result = spawnSync('git', args, {cwd: repo, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024});
    if (result.status !== 0) throw new Error(`git ${args[0]} failed: ${(result.stderr || result.stdout || result.error?.message || '').trim()}`);
    return result.stdout;
  };
  const {errors, byTag} = check(source, {images, tag, allowMissing});
  if (errors.length > 0) throw new Error(`The images do not fit the documentation (node scripts/check-docs-images.mjs --images ${images}):\n${errors.slice(0, 20).join('\n')}`);
  const wanted = [...byTag.get(tag).keys()];
  if (wanted.length === 0) throw new Error(`No version shows an image of the tag ${tag}.`);

  if (!existsSync(path.join(repo, '.git'))) throw new Error(`${repo} is not the top of a Git clone.`);
  // The release goes to main: the working set (publish-run-images.mjs) must not get there with it.
  if (git('branch', '--show-current').trim() === 'work') throw new Error(`${repo} is on the branch work, the generator's working set: git -C "${repo}" switch main`);
  if (git('status', '--porcelain').trim()) throw new Error(`${repo} has uncommitted changes.`);
  const entries = [...readdirSync(repo), ...(template ? readdirSync(template) : [])];
  const foreign = entries.filter(name => !ALLOWED.has(name));
  if (foreign.length > 0) throw new Error(`The images repository holds only pictures and their license, found: ${foreign.join(', ')}.`);
  const known = git('tag', '--list', tag).trim() || (git('remote').split(/\s+/).includes('origin') && git('ls-remote', '--tags', 'origin', `refs/tags/${tag}`).trim());
  if (known) throw new Error(`The tag ${tag} exists. A published tag is never moved: choose another one (docs-site/docs-images.config.json).`);

  if (template) cpSync(template, repo, {recursive: true});
  for (const required of ['README.md', 'LICENSE.md', '.gitattributes']) {
    if (!existsSync(path.join(repo, required))) throw new Error(`${repo} has no ${required}: use --template for the first commit.`);
  }
  rmSync(path.join(repo, 'img'), {recursive: true, force: true});
  for (const file of wanted) {
    const target = path.join(repo, file);
    mkdirSync(path.dirname(target), {recursive: true});
    copyFileSync(path.join(images, file), target);
  }
  git('add', '--all');
  git('commit', '--quiet', '--allow-empty', '-m', `Documentation screenshots ${tag}`);
  const committed = git('ls-tree', '-r', '-z', '--name-only', 'HEAD', 'img').split('\0').filter(Boolean);
  if (committed.length !== wanted.length) throw new Error(`The commit holds ${committed.length} of ${wanted.length} images.`);
  git('tag', tag);
  log(`${tag}: ${wanted.length} images in commit ${git('rev-parse', '--short', 'HEAD').trim()} of ${repo}. Publish them with:`);
  log(`  git -C "${repo}" push origin HEAD:main`);
  log(`  git -C "${repo}" push origin refs/tags/${tag}`);
  return wanted;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const {values} = parseArgs({options: {
      images: {type: 'string'}, repo: {type: 'string'}, tag: {type: 'string'}, template: {type: 'string'}, source: {type: 'string'}, 'allow-missing': {type: 'boolean'},
    }});
    if (!values.images || !values.repo || !values.tag) throw new Error('Usage: node scripts/docs-images/release-images.mjs --images <dir> --repo <clone> --tag <tag> [--template <dir>] [--allow-missing]');
    release({
      source: path.resolve(values.source ?? path.join(path.dirname(fileURLToPath(import.meta.url)), '../..')),
      images: path.resolve(values.images), repo: path.resolve(values.repo), tag: values.tag,
      template: values.template && path.resolve(values.template), allowMissing: values['allow-missing'],
    });
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
