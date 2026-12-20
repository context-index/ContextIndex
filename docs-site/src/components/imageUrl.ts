// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The addresses of the documentation screenshots, built here and nowhere else (docs-site/README.md, "Screenshots"). The images are not
// part of the site: they are in a public repository of their own, one tag per release, and the pages link them there. Which repository,
// which host and which tag: docs-site/docs-images.config.json.
// Plain TypeScript without React, so `node --test` (tests/image-url.test.mjs) and the check scripts run it too.

/** docs-site/docs-images.config.json. */
export type DocsImagesConfig = {
  /** The repository of the images, `<owner>/<name>`. */
  repository: string;
  /** The address of the repository's root: https, ending in a slash, with the placeholders {repository}, {owner}, {name} and {tag}. */
  base: string;
  /** The tag whose images each version of the documentation shows: `current` (Next, the pages of main) and every cut version. */
  tags: Record<string, string>;
};

const REPOSITORY = /^([A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)\/([A-Za-z0-9_][A-Za-z0-9._-]*)$/;
const TAG = /^[A-Za-z0-9](?:[A-Za-z0-9._-]*[A-Za-z0-9])?$/;
const BASE = /^https:\/\/[a-z0-9.-]+\/(?:[A-Za-z0-9._@~-]+\/)*$/;
const FILE = /^img\/docs\/(?:[^/\\]+\/)*[^/\\]+\.[a-z]{2}\.(?:light|dark)\.(?:webp|png|avif)$/;

/** The address (with its final slash) that the images of a version of the documentation are below. Throws for a configuration it cannot use. */
export function imageBase(config: DocsImagesConfig, version: string): string {
  const repository = REPOSITORY.exec(config.repository);
  if (!repository) throw new Error(`docs-images.config.json: "repository" must be <owner>/<name>, found "${config.repository}".`);
  const tag = Object.hasOwn(config.tags, version) ? config.tags[version] : undefined;
  if (tag === undefined) throw new Error(`docs-images.config.json: "tags" has no entry for the documentation version "${version}".`);
  if (!TAG.test(tag) || tag.includes('..')) throw new Error(`docs-images.config.json: "${tag}" is not a tag name for "${version}".`);
  const values: Record<string, string> = {repository: repository[0], owner: repository[1], name: repository[2], tag};
  const base = config.base.replace(/\{(repository|owner|name|tag)\}/g, (_, key: string) => values[key]);
  if (!BASE.test(base) || /\/\.{1,2}\//.test(base)) {
    throw new Error(`docs-images.config.json: "base" must give an https address that ends in a slash, found "${base}".`);
  }
  return base;
}

/** The address of one image: the base of its version and its path in the repository (`img/docs/<name>.<lang>.<theme>.webp`). */
export function imageUrl(base: string, file: string): string {
  const segments = file.split('/');
  if (!FILE.test(file) || segments.some(segment => segment === '.' || segment === '..')) {
    throw new Error(`Not the path of a documentation screenshot: "${file}".`);
  }
  return base + segments.map(encodeURIComponent).join('/');
}
