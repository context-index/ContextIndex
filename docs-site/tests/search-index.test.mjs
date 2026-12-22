// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The compressed search index: written by scripts/compress-search-index.mjs, read by src/components/searchIndex.ts in the worker of the
// search plugin, which scripts/search-index-loader.cjs adapts. Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import path from 'node:path';
import loader from '../scripts/search-index-loader.cjs';
import {compressSearchIndexes} from '../scripts/compress-search-index.mjs';
import {compressedUrl, fetchSearchIndex} from '../src/components/searchIndex.ts';

const index = [{documents: [{i: 1, t: 'Αναζήτηση البحث'}], index: {}}];

/** Runs `action` with a fetch that serves `files` (URL → body) and answers 404 for anything else; returns the requested URLs. */
async function withFetch(files, action) {
  const original = globalThis.fetch;
  const requested = [];
  globalThis.fetch = async url => {
    requested.push(url);
    return url in files ? new Response(files[url]) : new Response('not found', {status: 404});
  };
  try {
    await action();
  } finally {
    globalThis.fetch = original;
  }
  return requested;
}

test('every search index of the build is replaced by its compressed file, which the search reads back unchanged', async () => {
  const root = mkdtempSync(path.join(tmpdir(), 'ci-search-index-'));
  try {
    const folders = ['', 'docs/next', 'ar', 'ar/docs/next'];
    for (const folder of folders) {
      mkdirSync(path.join(root, folder), {recursive: true});
      writeFileSync(path.join(root, folder, 'search-index.json'), JSON.stringify(index));
    }
    writeFileSync(path.join(root, 'other.json'), '{}');
    assert.equal(compressSearchIndexes(root).files, folders.length);
    for (const folder of folders) assert.ok(!existsSync(path.join(root, folder, 'search-index.json')));
    assert.ok(existsSync(path.join(root, 'other.json')));
    const body = readFileSync(path.join(root, 'ar/docs/next/search-index.json.gz'));
    const requested = await withFetch({'/ar/docs/next/search-index.json.gz?_=1': body}, async () => {
      assert.deepEqual(await fetchSearchIndex('/ar/docs/next/search-index.json?_=1'), index);
    });
    assert.deepEqual(requested, ['/ar/docs/next/search-index.json.gz?_=1']);
  } finally {
    rmSync(root, {recursive: true, force: true});
  }
});

test('an index the server already decompressed, an uncompressed build and a missing index', async () => {
  assert.equal(compressedUrl('/search-index.json'), '/search-index.json.gz');
  await withFetch({'/search-index.json.gz': JSON.stringify(index)}, async () => {
    assert.deepEqual(await fetchSearchIndex('/search-index.json'), index);
  });
  await withFetch({'/search-index.json': JSON.stringify(index)}, async () => {
    assert.deepEqual(await fetchSearchIndex('/search-index.json'), index);
  });
  await withFetch({}, async () => {
    await assert.rejects(fetchSearchIndex('/search-index.json'), /HTTP 404/);
  });
});

test('the loader replaces the read of the plugin and refuses a worker it does not know', () => {
  const adapted = loader('const json = (await (await fetch(url)).json());');
  assert.match(adapted, /^import \{fetchSearchIndex\} from '@site\/src\/components\/searchIndex';\n/);
  assert.match(adapted, /const json = \(await fetchSearchIndex\(url\)\);/);
  assert.throws(() => loader('const json = await load(url);'), /adapt scripts\/search-index-loader\.cjs/);
});
