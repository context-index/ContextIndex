#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Fetches the working set of the screenshot generator into docs-site/screenshots (ignored by Git): the orphan branch `docs-screenshots`,
// laid out as img/docs/<name>.<lang>.<theme>.webp. Building the site does not need it: the pages link the published images in their own
// repository (docs-images.config.json). The development server shows the local images instead when the folder exists.
//
//   node scripts/fetch-screenshots.mjs                 a copy of img/docs of the branch, to preview new captures before they are published
//   node scripts/fetch-screenshots.mjs --worktree      a Git worktree of the branch, for the screenshot generator (commit there)
//
// Options: --remote <name> (default origin), --branch <name> (default docs-screenshots), --depth <n> (a shallow fetch, for CI),
// --ref <ref> (export this commit instead; no fetch).
//
// The branch is fetched from the remote when the remote has it. The copy is taken from the remote's branch, or from the local branch
// when that one is ahead (screenshots committed here and not pushed yet) or the remote has no such branch. A worktree is fast-forwarded
// to the remote's branch when it is behind. docs-site/README.md ("Screenshots") explains the layout and the workflow.
import {spawn, spawnSync} from 'node:child_process';
import {existsSync, mkdirSync, readdirSync, rmSync, statSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const target = path.join(site, 'screenshots');

const args = process.argv.slice(2);
const option = (name, fallback) => {
  const i = args.indexOf(name);
  return i >= 0 && i + 1 < args.length ? args[i + 1] : fallback;
};
const worktree = args.includes('--worktree');
const remote = option('--remote', 'origin');
const branch = option('--branch', 'docs-screenshots');
const depth = option('--depth', null);
const explicitRef = option('--ref', null);

function git(gitArgs, {cwd = site, allowFailure = false} = {}) {
  const result = spawnSync('git', gitArgs, {cwd, encoding: 'utf8'});
  if (result.status !== 0 && !allowFailure) {
    throw new Error(`git ${gitArgs.join(' ')} failed:\n${result.stderr || result.stdout}`);
  }
  return result.status === 0 ? result.stdout.trim() : null;
}

const exists = ref => git(['rev-parse', '--verify', '--quiet', `${ref}^{commit}`], {allowFailure: true}) !== null;
const isAncestor = (a, b) => spawnSync('git', ['merge-base', '--is-ancestor', a, b], {cwd: site}).status === 0;
const isWorktree = dir => existsSync(path.join(dir, '.git'));

/** Fetches the remote's branch into refs/remotes/<remote>/<branch>; returns that ref, or null when the remote has no such branch. */
function fetchRemote() {
  if (git(['remote', 'get-url', remote], {allowFailure: true}) === null) return null;
  const fetchArgs = ['fetch', '--no-tags', ...(depth ? ['--depth', depth] : []), remote, `+refs/heads/${branch}:refs/remotes/${remote}/${branch}`];
  const result = spawnSync('git', fetchArgs, {cwd: site, encoding: 'utf8'});
  if (result.status !== 0) {
    console.log(`The remote ${remote} has no branch ${branch} (or is not reachable): ${(result.stderr || '').trim().split('\n')[0]}`);
    return null;
  }
  return `refs/remotes/${remote}/${branch}`;
}

function chooseRef(remoteRef) {
  const local = `refs/heads/${branch}`;
  const hasLocal = exists(local);
  if (remoteRef && hasLocal && isAncestor(remoteRef, local) && !isAncestor(local, remoteRef)) {
    console.log(`The local branch ${branch} is ahead of ${remote}/${branch}: using the local branch.`);
    return local;
  }
  if (remoteRef) return remoteRef;
  if (hasLocal) return local;
  throw new Error(`No branch ${branch}: neither on the remote ${remote} nor locally. See docs-site/README.md ("Screenshots").`);
}

async function exportCopy(ref) {
  if (isWorktree(target)) {
    throw new Error(`${target} is a worktree of ${branch} (made with --worktree). Update it there (git pull), or remove it ` +
      `(git worktree remove docs-site/screenshots) before fetching a copy.`);
  }
  rmSync(target, {recursive: true, force: true});
  mkdirSync(target, {recursive: true});
  // git archive | tar -x: only img/docs, no .git, no other files of the branch.
  await new Promise((resolve, reject) => {
    // From the repository's top: the path is the branch's own (img/docs), not one below docs-site/.
    const top = git(['rev-parse', '--show-toplevel']);
    const archive = spawn('git', ['archive', '--format=tar', ref, 'img/docs'], {cwd: top, stdio: ['ignore', 'pipe', 'inherit']});
    const tar = spawn('tar', ['-x', '-f', '-', '-C', target.replaceAll('\\', '/')], {stdio: ['pipe', 'inherit', 'inherit']});
    archive.stdout.pipe(tar.stdin);
    let pending = 2;
    const done = (what, code) => {
      if (code !== 0) reject(new Error(`${what} exited with ${code}`));
      else if (--pending === 0) resolve();
    };
    archive.on('error', reject);
    tar.on('error', reject);
    archive.on('close', code => done('git archive', code));
    tar.on('close', code => done('tar', code));
  });
}

function makeWorktree(remoteRef) {
  if (isWorktree(target)) {
    const head = git(['rev-parse', '--abbrev-ref', 'HEAD'], {cwd: target});
    if (remoteRef && exists(remoteRef) && isAncestor('HEAD', remoteRef) && git(['rev-parse', 'HEAD'], {cwd: target}) !== git(['rev-parse', remoteRef])) {
      git(['merge', '--ff-only', remoteRef], {cwd: target});
      console.log(`Worktree ${target} (${head}) fast-forwarded to ${remote}/${branch}.`);
    } else {
      console.log(`Worktree ${target} (${head}) is up to date with what was fetched.`);
    }
    return;
  }
  // An earlier copy (no .git) is replaced by the worktree.
  if (existsSync(target)) rmSync(target, {recursive: true, force: true});
  if (exists(`refs/heads/${branch}`)) {
    git(['worktree', 'add', target, branch]);
  } else if (remoteRef) {
    git(['worktree', 'add', '--track', '-b', branch, target, remoteRef]);
  } else {
    throw new Error(`No branch ${branch}: neither on the remote ${remote} nor locally. See docs-site/README.md ("Screenshots").`);
  }
  console.log(`Worktree of ${branch} at ${target}: the screenshot generator writes img/docs there; commit and push from there.`);
}

function countImages(dir) {
  let count = 0;
  let bytes = 0;
  const stack = [dir];
  while (stack.length > 0) {
    const d = stack.pop();
    if (!existsSync(d)) continue;
    for (const entry of readdirSync(d, {withFileTypes: true})) {
      const full = path.join(d, entry.name);
      if (entry.isDirectory()) stack.push(full);
      else if (entry.name.endsWith('.webp')) {
        count++;
        bytes += statSync(full).size;
      }
    }
  }
  return {count, bytes};
}

try {
  if (worktree) {
    makeWorktree(explicitRef ? null : fetchRemote());
  } else {
    const ref = explicitRef ?? chooseRef(fetchRemote());
    await exportCopy(ref);
    console.log(`Copied img/docs of ${ref} (${git(['rev-parse', '--short', ref])}) to ${target}.`);
  }
  const {count, bytes} = countImages(path.join(target, 'img', 'docs'));
  console.log(`${count} screenshots, ${(bytes / 1024 / 1024).toFixed(1)} MB in ${path.join(target, 'img', 'docs')}.`);
} catch (error) {
  console.error(error.message);
  process.exit(1);
}
