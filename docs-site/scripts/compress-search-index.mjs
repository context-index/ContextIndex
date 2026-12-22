#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Stores the search indexes of the built site (one per language and version, 14 to 22 MB of JSON each) as search-index.json.gz, about a
// quarter of the size. The search worker decompresses them in the browser (src/components/searchIndex.ts). Runs after every build
// (npm run build → postbuild), before the size check.
//
//   node scripts/compress-search-index.mjs [<build folder>]
import {readFileSync, readdirSync, rmSync, writeFileSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {gzipSync} from 'node:zlib';

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

/** Replaces every search-index*.json below a folder with its .gz: {files, before, after} (bytes). */
export function compressSearchIndexes(root) {
  const result = {files: 0, before: 0, after: 0};
  for (const entry of readdirSync(root, {withFileTypes: true, recursive: true})) {
    if (!entry.isFile() || !/^search-index.*\.json$/.test(entry.name)) continue;
    const file = path.join(entry.parentPath, entry.name);
    const content = readFileSync(file);
    const compressed = gzipSync(content, {level: 9});
    writeFileSync(`${file}.gz`, compressed);
    rmSync(file);
    result.files++;
    result.before += content.length;
    result.after += compressed.length;
  }
  return result;
}

const MB = 1024 * 1024;

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const {files, before, after} = compressSearchIndexes(path.resolve(process.argv[2] ?? path.join(site, 'build')));
  if (files === 0) {
    console.error('The build has no search index (search-index*.json): the search would find nothing.');
    process.exit(1);
  }
  console.log(`Search index: ${files} files compressed from ${(before / MB).toFixed(1)} MB to ${(after / MB).toFixed(1)} MB.`);
}
