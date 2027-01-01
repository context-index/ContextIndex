// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Which problems of the built-pages check (scripts/check-built-images.mjs) --allow-missing may turn into a warning: a deferred or
// missing capture, never a real defect. Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {isCoverageGap} from '../scripts/check-built-images.mjs';

test('isCoverageGap: a missing or deferred capture, not a defect of a page that does show one', () => {
  assert.equal(isCoverageGap('no built page shows a current capture in this language and theme'), true);
  assert.equal(isCoverageGap('a/one.en.dark: shows the fallback text'), true);
  assert.equal(isCoverageGap('the theme is light, expected dark'), false);
  assert.equal(isCoverageGap('the direction is ltr'), false);
  assert.equal(isCoverageGap('no screenshot is visible'), false);
  assert.equal(isCoverageGap('a/one.en.dark: https://images.example/a/one.en.dark.webp is not below https://images.example/'), false);
  assert.equal(isCoverageGap('a/one.en.dark: https://images.example/a/one.en.dark.webp answers 404'), false);
  assert.equal(isCoverageGap('a/one.en.dark: https://images.example/a/one.en.dark.webp has no natural width in the browser'), false);
  assert.equal(isCoverageGap('a/one.en.dark: takes no room on the page'), false);
});
