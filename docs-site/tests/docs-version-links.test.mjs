// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The links of the section tabs inside the version of the documentation that is open (src/components/docsVersion.ts). Run: npm test
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {docsRoute, versionedPath} from '../src/components/docsVersion.ts';

const siteDir = path.join(path.dirname(fileURLToPath(import.meta.url)), '..');

test('the route of a version is read from its path, below the base URL of the language', () => {
  assert.equal(docsRoute('/docs/next', '/'), '/docs/next');
  assert.equal(docsRoute('/docs', '/'), '/docs');
  assert.equal(docsRoute('/de/docs/0.9', '/de/'), '/docs/0.9');
  assert.equal(docsRoute('/ContextIndex/docs', '/ContextIndex/'), '/docs');
  assert.equal(docsRoute('/docs/0.9/', '/'), '/docs/0.9');
  assert.equal(docsRoute(undefined, '/'), '/docs', 'outside the documentation: the latest release');
});

test('a section tab keeps the reader in the open version', () => {
  assert.equal(versionedPath('/docs/user-guide', '/docs/next'), '/docs/next/user-guide');
  assert.equal(versionedPath('/docs/cli', '/docs/0.9'), '/docs/0.9/cli');
  assert.equal(versionedPath('/docs/cli', '/docs'), '/docs/cli');
  assert.equal(versionedPath('/docs', '/docs/next'), '/docs/next');
  assert.equal(versionedPath('/docsify', '/docs/next'), '/docsify', 'only the docs folder is rewritten');
  assert.equal(versionedPath('https://example.org/docs/cli', '/docs/next'), 'https://example.org/docs/cli');
});

test('the section tabs are active inside every version', () => {
  const config = readFileSync(path.join(siteDir, 'docusaurus.config.ts'), 'utf8');
  const prefix = /const V = '([^']*)';/.exec(config);
  assert.ok(prefix, 'the version prefix of the tab expressions');
  const version = new RegExp(`^${prefix[1].replace(/\\\\/g, '\\')}$`);
  assert.ok(version.test('') && version.test('next/') && version.test('0.9/') && version.test('0.10/'));
  assert.ok(!version.test('0.9') && !version.test('latest/'));
  const tabs = [...config.matchAll(/activeBaseRegex: '\/docs\/' \+ V \+ '([^']*)'/g)].map(match => new RegExp(`/docs/${prefix[1].replace(/\\\\/g, '\\')}${match[1]}`));
  assert.equal(tabs.length, 5);
  for (const url of ['/docs/user-guide/search', '/docs/next/user-guide/search', '/docs/0.9/user-guide/search', '/de/docs/0.10/user-guide/search']) {
    assert.equal(tabs.filter(tab => tab.test(url)).length, 1, url);
  }
});
