#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Checks the documentation screenshots without building the site (Node 22.18 or later, no packages):
//
//   node scripts/check-docs-images.mjs                    the pages, the registry, the site metadata and the configured addresses agree
//   node scripts/check-docs-images.mjs --images <dir>     and <dir> (with img/docs/…) has every image, with the registered content
//   node scripts/check-docs-images.mjs --remote           and every tag of the images repository has every image (lists the tag, no download)
//
// Options: --tag <tag> (--images holds the images of this tag; default: the tag of `current` in docs-site/docs-images.config.json),
// --allow-missing (a page may ask for a registered screenshot that has no capture yet: a warning instead of an error; the page shows its
// "being prepared" notice), --source <dir> (another checkout of this repository; default: this one).
//
// Fails when a page names a screenshot that is not registered or has no image, when an entry that the pages show cannot be linked, or when
// its image is not there. The comparison is case-sensitive, as the web server's is.
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {existsSync, mkdtempSync, readdirSync, readFileSync, rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {parseArgs} from 'node:util';
import screenshots from '../docs-site/scripts/current-screenshots.cjs';
import versions from '../docs-site/scripts/docs-versions.cjs';
import {pagesWithScreenshots} from '../docs-site/scripts/docs-pages.mjs';
import {imageBase, imageUrl} from '../docs-site/src/components/imageUrl.ts';

/** The pages' names against the registered variants of their version. Returns {errors, missing}: `missing` are registered, not captured. */
export function checkPages(site, version) {
  const captured = new Map();
  for (const {id, image} of screenshots.variantsOf(version, site)) captured.set(id, captured.get(id) || image !== null);
  // "No image" means no capture was ever made. An outdated capture exists: the page shows its notice until it is renewed.
  if (version === 'current') {
    for (const {id, status} of screenshots.variantsOf(version, site)) if (status === 'outdated') captured.set(id, true);
  }
  const errors = [];
  const missing = new Map();
  for (const locale of versions.LOCALES) {
    for (const {file, shots} of pagesWithScreenshots(site, version, locale)) {
      for (const {name, pending} of shots) {
        if (name === null) errors.push(`${file}: a <Screenshot> without a literal name.`);
        else if (!captured.has(name)) {
          if (!pending) errors.push(`${file}: "${name}" is not a registered screenshot.`);
        } else if (!captured.get(name) && !missing.has(name)) missing.set(name, file);
      }
    }
  }
  return {errors, missing};
}

/** The images a version shows, as file → sha256, and the problems of their entries (a path that cannot be linked, no size). */
export function imagesOf(site, version, base) {
  const errors = [];
  const files = new Map();
  for (const {id, language, theme, image} of screenshots.variantsOf(version, site)) {
    if (!image) continue;
    const where = `${version}: ${id} (${language}, ${theme})`;
    try {
      imageUrl(base, image.file);
    } catch (error) {
      errors.push(`${where}: ${error.message}`);
      continue;
    }
    if (!image.file.startsWith(`img/docs/${id}.${language}.${theme}.`)) errors.push(`${where}: is stored as ${image.file}.`);
    if (!(image.width > 0 && image.height > 0)) errors.push(`${where}: has no width and height.`);
    if (!/^[0-9a-f]{64}$/.test(image.sha256 ?? '')) errors.push(`${where}: has no SHA-256.`);
    files.set(image.file, image.sha256);
  }
  return {errors, files};
}

/** Every file below <dir>/img/docs, as paths of the images repository. */
export function localImages(dir) {
  const root = path.join(dir, 'img', 'docs');
  if (!existsSync(root)) throw new Error(`${root} does not exist.`);
  return new Set(readdirSync(root, {recursive: true, withFileTypes: true}).filter(entry => entry.isFile())
    .map(entry => path.relative(dir, path.join(entry.parentPath, entry.name)).split(path.sep).join('/')));
}

/** Every file of a tag of the images repository, read with Git without the images themselves. */
function remoteImages(repository, tag) {
  const dir = mkdtempSync(path.join(tmpdir(), 'ci-docs-images-'));
  const git = (...args) => {
    const result = spawnSync('git', args, {cwd: dir, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024, env: {...process.env, GIT_TERMINAL_PROMPT: '0'}});
    if (result.status !== 0) throw new Error(`Cannot read the tag ${tag} of ${repository}: ${(result.stderr || result.error?.message || '').trim()}`);
    return result.stdout;
  };
  try {
    git('init', '--quiet');
    git('fetch', '--quiet', '--no-tags', '--depth', '1', '--filter=blob:none', `https://github.com/${repository}.git`, `refs/tags/${tag}`);
    return new Set(git('ls-tree', '-r', '-z', '--name-only', 'FETCH_HEAD').split('\0').filter(Boolean));
  } finally {
    rmSync(dir, {recursive: true, force: true});
  }
}

/** All checks of a checkout; returns {errors, warnings, info, byTag: tag → (file → sha256)}. `remote(repository, tag)` lists a tag (tests replace it). */
export function check(source, {images, tag, remote, allowMissing = false} = {}) {
  const site = path.join(source, 'docs-site');
  const config = screenshots.readImagesConfig(site);
  const errors = [];
  const warnings = [];
  const info = [];
  const byTag = new Map();
  for (const version of ['current', ...versions.readVersions(site)]) {
    const pages = checkPages(site, version);
    errors.push(...pages.errors);
    if (version === 'current') {
      for (const [name, file] of pages.missing) (allowMissing ? warnings : errors).push(`${file}: "${name}" has no image yet.`);
    }
    const base = imageBase(config, version);
    const found = imagesOf(site, version, base);
    errors.push(...found.errors);
    // A cut version is frozen: what had no current capture then keeps its notice.
    const notices = version === 'current' ? '' : `; ${pages.missing.size} screenshots of its pages had no current capture at the cut and show the notice`;
    info.push(`${version}: ${found.files.size} images below ${base}${notices}`);
    const versionTag = config.tags[version];
    if (!byTag.has(versionTag)) byTag.set(versionTag, new Map());
    const wanted = byTag.get(versionTag);
    for (const [file, sha256] of found.files) {
      if (wanted.has(file) && wanted.get(file) !== sha256) {
        errors.push(`${version}: ${file} is a different image than in another version of the tag ${versionTag}: give the version a tag of its own.`);
      }
      wanted.set(file, sha256);
    }
  }
  if (images) {
    const imagesTag = tag ?? config.tags.current;
    const wanted = byTag.get(imagesTag);
    if (!wanted) throw new Error(`No version of the documentation shows the tag ${imagesTag}.`);
    const present = localImages(images);
    for (const [file, sha256] of wanted) {
      if (!present.has(file)) errors.push(`${file}: not in ${images}.`);
      else if (createHash('sha256').update(readFileSync(path.join(images, file))).digest('hex') !== sha256) errors.push(`${file}: ${images} has another image than the registry.`);
    }
    info.push(`${images}: ${wanted.size} images of the tag ${imagesTag} compared.`);
  }
  if (remote) {
    for (const [remoteTag, wanted] of byTag) {
      const present = remote(config.repository, remoteTag);
      for (const file of wanted.keys()) if (!present.has(file)) errors.push(`${file}: not in the tag ${remoteTag} of ${config.repository}.`);
      info.push(`${config.repository}, tag ${remoteTag}: ${wanted.size} images looked up.`);
    }
  }
  return {errors, warnings, info, byTag};
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const SHOWN = 50;
  const print = (write, label, lines) => {
    for (const line of lines.slice(0, SHOWN)) write(`${label}: ${line}`);
    if (lines.length > SHOWN) write(`${label}: … and ${lines.length - SHOWN} more.`);
  };
  try {
    const {values} = parseArgs({options: {
      images: {type: 'string'}, tag: {type: 'string'}, source: {type: 'string'}, remote: {type: 'boolean'}, 'allow-missing': {type: 'boolean'},
    }});
    const source = path.resolve(values.source ?? path.join(path.dirname(fileURLToPath(import.meta.url)), '..'));
    const result = check(source, {
      images: values.images && path.resolve(values.images), tag: values.tag, remote: values.remote && remoteImages, allowMissing: values['allow-missing'],
    });
    for (const line of result.info) console.log(line);
    print(console.warn, 'Warning', result.warnings);
    print(console.error, 'Error', result.errors);
    console.log(result.errors.length > 0 ? `${result.errors.length} problems.` : 'The documentation screenshots are consistent.');
    if (result.errors.length > 0) process.exitCode = 1;
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
