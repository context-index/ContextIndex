// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The images repository's branch work: fetching it (scripts/fetch-screenshots.mjs) and putting the images of a generator run into it
// (scripts/docs-images/publish-run-images.mjs at the top of the repository). Local repositories only, no network.
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {appendFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import path from 'node:path';
import {pathToFileURL} from 'node:url';
import {fetchScreenshots} from '../scripts/fetch-screenshots.mjs';
import {publish, readManifest} from '../../scripts/docs-images/publish-run-images.mjs';
import {release} from '../../scripts/docs-images/release-images.mjs';

const EN = 'img/docs/a/one.en.light.webp';
const DE = 'img/docs/a/one.de.light.webp';

function git(cwd, ...args) {
  const result = spawnSync('git', args, {cwd, encoding: 'utf8'});
  assert.equal(result.status, 0, `git ${args.join(' ')}: ${result.stderr}`);
  return result.stdout.trim();
}

function write(root, file, content) {
  mkdirSync(path.dirname(path.join(root, file)), {recursive: true});
  writeFileSync(path.join(root, file), content);
}

function identify(repo) {
  appendFileSync(path.join(repo, '.git/config'), '[user]\n\tname = Docs test\n\temail = docs@example.invalid\n[commit]\n\tgpgsign = false\n[core]\n\thooksPath = .none\n');
}

/** An images repository ("GitHub", bare) with one image per language on work, and a folder for clones. */
function setup(t) {
  const root = mkdtempSync(path.join(tmpdir(), 'ci-docs-work-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const seed = path.join(root, 'seed');
  mkdirSync(seed);
  git(seed, 'init', '-q', '-b', 'main');
  identify(seed);
  for (const [file, content] of [['README.md', 'readme'], ['LICENSE.md', 'license'], ['.gitattributes', '* -text\n'], [EN, 'en 1'], [DE, 'de 1']]) write(seed, file, content);
  git(seed, 'add', '-A');
  git(seed, 'commit', '-q', '-m', 'seed');
  git(seed, 'branch', 'work');
  const origin = path.join(root, 'origin.git');
  git(root, 'clone', '-q', '--bare', seed, origin);
  return {root, origin, url: pathToFileURL(origin).href, clone: path.join(root, 'clone')};
}

function artifact(root, images, change = manifest => manifest) {
  const folder = mkdtempSync(path.join(root, 'artifact-'));
  const manifest = {run: '42', commit: 'abc123', images: {}};
  for (const [file, content] of Object.entries(images)) {
    write(folder, file, content);
    (manifest.images[file.split('.').at(-3)] ??= []).push({file, sha256: createHash('sha256').update(content).digest('hex'), bytes: content.length});
  }
  writeFileSync(path.join(folder, 'manifest.json'), JSON.stringify(change(manifest)));
  return folder;
}

const silent = () => {};

test('fetch-screenshots clones the branch work, fast-forwards it and keeps own commits', t => {
  const {root, url, clone} = setup(t);
  write(clone, 'img/docs/old.webp', 'a copy from before');
  assert.equal(fetchScreenshots({repo: url, target: clone, log: silent}), 2);
  assert.equal(git(clone, 'branch', '--show-current'), 'work');
  assert.equal(git(clone, 'rev-parse', '--is-shallow-repository'), 'true');
  assert.ok(!existsSync(path.join(clone, 'img/docs/old.webp')), 'the copy without Git data is replaced');

  const other = path.join(root, 'other');
  git(root, 'clone', '-q', '-b', 'work', url, other);
  identify(other);
  const pushed = (file, content) => { write(other, file, content); git(other, 'add', '-A'); git(other, 'commit', '-q', '-m', content); git(other, 'push', '-q', 'origin', 'work'); };
  pushed(EN, 'en 2');
  fetchScreenshots({repo: url, target: clone, log: silent});
  assert.equal(readFileSync(path.join(clone, EN), 'utf8'), 'en 2');

  identify(clone);
  write(clone, DE, 'de own');
  git(clone, 'commit', '-q', '-a', '-m', 'own');
  fetchScreenshots({repo: url, target: clone, log: silent});
  assert.equal(readFileSync(path.join(clone, DE), 'utf8'), 'de own');
  pushed(EN, 'en 3');
  assert.throws(() => fetchScreenshots({repo: url, target: clone, log: silent}), /cannot be fast-forwarded/);
  assert.equal(readFileSync(path.join(clone, DE), 'utf8'), 'de own');
});

test('fetch-screenshots names a missing branch and an old worktree', t => {
  const {url, clone} = setup(t);
  assert.throws(() => fetchScreenshots({repo: url, branch: 'none', target: clone, log: silent}), /git clone .*failed/);
  mkdirSync(clone, {recursive: true});
  writeFileSync(path.join(clone, '.git'), 'gitdir: elsewhere\n');
  assert.throws(() => fetchScreenshots({repo: url, target: clone, log: silent}), /is a worktree of this repository/);
  assert.ok(existsSync(path.join(clone, '.git')), 'nothing was deleted');
});

test('publish-run-images makes one commit per language and pushes nothing', t => {
  const {root, origin, url, clone} = setup(t);
  fetchScreenshots({repo: url, target: clone, log: silent});
  identify(clone);
  const before = git(origin, 'rev-parse', 'work');
  const folder = artifact(root, {[EN]: 'en 2', [DE]: 'de 2', 'img/docs/b/new.de.dark.webp': 'new'});
  const lines = [];
  assert.equal(publish({folder, repo: clone, log: line => lines.push(line)}), 2);
  assert.deepEqual(git(clone, 'log', '--format=%s', '-2').split('\n').sort(), ['Documentation screenshots (de) from run 42 of abc123', 'Documentation screenshots (en) from run 42 of abc123']);
  assert.equal(git(clone, 'status', '--porcelain'), '');
  assert.equal(readFileSync(path.join(clone, 'img/docs/b/new.de.dark.webp'), 'utf8'), 'new');
  assert.match(lines.at(-1), /git -C ".*clone" push origin work$/);
  assert.equal(git(origin, 'rev-parse', 'work'), before);
  assert.equal(publish({folder, repo: clone, log: silent}), 0, 'a second time changes nothing');
});

test('publish-run-images refuses an artifact that is not what its manifest says', t => {
  const {root} = setup(t);
  const bad = (images, change, message) => assert.throws(() => readManifest(artifact(root, images, change)), message);
  bad({[EN]: 'x'}, m => { m.images.en[0].sha256 = '0'.repeat(64); return m; }, /another image than the manifest's/);
  bad({[EN]: 'x'}, m => { m.images.en[0].file = 'img/docs/a/two.en.light.webp'; return m; }, /not in the artifact/);
  bad({[EN]: 'x'}, m => { m.images.en[0].file = '../outside.en.light.webp'; return m; }, /is not an image/);
  bad({[EN]: 'x'}, m => { m.images = {de: m.images.en}; return m; }, /is not an image of the language "de"/);
  bad({[EN]: 'x'}, m => ({...m, run: '1; rm'}), /not valid/);
  assert.throws(() => readManifest(root), /no manifest\.json/);
});

test('publish-run-images refuses another branch, changes and a clone that is behind; release-images refuses work', t => {
  const {root, url, clone} = setup(t);
  git(root, 'clone', '-q', '-b', 'main', url, clone);
  identify(clone);
  const folder = artifact(root, {[EN]: 'en 2'});
  const attempt = () => publish({folder, repo: clone, log: silent});
  assert.throws(attempt, /is on main, not on work/);
  git(clone, 'switch', '-q', 'work');
  write(clone, 'note.txt', 'x');
  assert.throws(attempt, /uncommitted changes/);
  rmSync(path.join(clone, 'note.txt'));
  const other = path.join(root, 'other');
  git(root, 'clone', '-q', '-b', 'work', url, other);
  identify(other);
  git(other, 'commit', '-q', '--allow-empty', '-m', 'newer');
  git(other, 'push', '-q', 'origin', 'work');
  assert.throws(attempt, /is behind origin\/work/);
  git(clone, 'pull', '-q', '--ff-only', 'origin', 'work');
  assert.equal(attempt(), 1);

  const site = path.join(root, 'site');
  const sha256 = createHash('sha256').update('en 2').digest('hex');
  write(site, 'docs-site/docs/page.mdx', '<Screenshot name="a/one" alt="One" />\n');
  write(site, 'docs-site/versions.json', '[]');
  write(site, 'docs-site/docs-images.config.json', JSON.stringify({repository: 'o/images', base: 'https://example.org/{tag}/', tags: {current: 'docs-1'}}));
  write(site, 'docs-site/src/data/screenshots.json', JSON.stringify({'a/one': {en: {light: {src: EN, width: 1, height: 1, kind: 'detail', marks: []}}}}));
  write(site, 'tools/media/screenshots/screenshots.registry.json', JSON.stringify({shots: [{id: 'a/one', variants: {'en.light': {status: 'valid', file: EN, sha256}}}]}));
  assert.throws(() => release({source: site, images: clone, repo: clone, tag: 'docs-1', log: silent}), /is on the branch work/);
});
