// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// The theme choice of <Screenshot> (src/components/screenshotThemes.ts). Run: npm test (node --test tests/*.test.mjs) in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {screenshotBlocks, marksMatch} from '../src/components/screenshotThemes.ts';

const light = {src: 'img/docs/a/b.en.light.webp', width: 800, height: 400, marks: ['one', 'two']};
const dark = {src: 'img/docs/a/b.en.dark.webp', width: 810, height: 420, marks: ['one', 'two']};

test('the dark capture shows in the dark theme, the light one in the light theme', () => {
  assert.deepEqual(screenshotBlocks({light, dark}, ['one', 'two']), [
    {theme: 'light', variant: light},
    {theme: 'dark', variant: dark},
  ]);
});

test('each theme keeps its own size and marks', () => {
  const [l, d] = screenshotBlocks({light, dark}, ['one', 'two']);
  assert.equal(l.variant.width, 800);
  assert.equal(d.variant.height, 420);
});

test('without a dark capture the light one shows in both themes, once', () => {
  assert.deepEqual(screenshotBlocks({light, dark: null}, ['one', 'two']), [{theme: null, variant: light}]);
  assert.deepEqual(screenshotBlocks({light}, ['one', 'two']), [{theme: null, variant: light}]);
});

test('a dark capture whose marks differ from the page falls back to the light one', () => {
  const stale = {...dark, marks: ['one']};
  assert.deepEqual(screenshotBlocks({light, dark: stale}, ['one', 'two']), [{theme: null, variant: light}]);
});

test('without a usable light capture the light theme shows the notice; the dark theme its own capture', () => {
  assert.deepEqual(screenshotBlocks({light: null, dark}, ['one', 'two']), [
    {theme: 'light', variant: null},
    {theme: 'dark', variant: dark},
  ]);
});

test('nothing usable: one notice for both themes', () => {
  assert.deepEqual(screenshotBlocks({}, []), [{theme: null, variant: null}]);
  assert.deepEqual(screenshotBlocks({light: null, dark: null}, []), [{theme: null, variant: null}]);
});

test('marks must match in number and order', () => {
  assert.equal(marksMatch(light, ['one', 'two']), true);
  assert.equal(marksMatch(light, ['two', 'one']), false);
  assert.equal(marksMatch({...light, marks: undefined}, []), true);
  assert.equal(marksMatch(null, []), false);
});
