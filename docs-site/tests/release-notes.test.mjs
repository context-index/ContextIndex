// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// The release notes page generated from CHANGELOG.md (scripts/release-notes.cjs). Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync, mkdirSync, readFileSync, rmSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import releaseNotes from '../scripts/release-notes.cjs';

const {LOCALES, TRANSLATION_KEYS, anchor, parseChangelog, renderPage, readTexts, writeReleaseNotesPages} = releaseNotes;
const siteDir = path.join(path.dirname(fileURLToPath(import.meta.url)), '..');
const fixture = path.join(siteDir, 'tests', 'fixtures', 'release-notes-changelog.md');
const versions = parseChangelog(readFileSync(fixture, 'utf8'));

test('the versions come in the order of the changelog, without [Unreleased] and without empty sections', () => {
  assert.deepEqual(versions.map(v => v.version), ['1.1.0', '1.0.0-beta.1']);
  assert.deepEqual(versions.map(v => v.date), ['2031-02-03', '2030-12-24']);
});

test('the highlights come first, as in the GitHub release', () => {
  assert.deepEqual(versions[0].sections.map(s => s.title), ['Highlights', 'Fixed', 'Something else']);
});

test('the anchors are stable', () => {
  assert.equal(anchor('0.9.0-beta.3'), '0-9-0-beta-3');
  assert.equal(anchor('1.0.0'), '1-0-0');
  assert.equal(anchor('Something else'), 'something-else');
});

test('the English page has an anchor and a GitHub release link per version, newest first', () => {
  const page = renderPage(versions, 'en', readTexts(siteDir, 'en'));
  assert.match(page, /^---\ntitle: "Release notes"\n/);
  // CommonMark, not MDX: the entries contain braces, angle brackets and autolinks.
  assert.match(page, /\nmdx:\n {2}format: md\n/);
  assert.ok(page.indexOf('## 1.1.0 {#1-1-0}') < page.indexOf('## 1.0.0-beta.1 {#1-0-0-beta-1}'));
  assert.ok(page.includes('[GitHub release](https://github.com/context-index/ContextIndex/releases/tag/v1.0.0-beta.1)'));
  assert.ok(page.includes('**3 February 2031**'));
  assert.ok(page.includes('### Highlights {#1-1-0-highlights}'));
  assert.ok(page.includes('### Something else {#1-1-0-something-else}'));
  assert.ok(!page.includes('Not released yet'));
  assert.ok(!page.includes('1.0.0-beta.2'));
  assert.ok(!page.includes('written in English'), 'the English page needs no note on the language');
});

test('links into the repository point to GitHub; code spans stay as written', () => {
  const page = renderPage(versions, 'en', readTexts(siteDir, 'en'));
  assert.ok(page.includes('[the plan](https://github.com/context-index/ContextIndex/blob/main/docs/RELEASING.md#release-notes-and-highlights)'));
  assert.ok(page.includes('`![alt](image.png)`'));
  assert.ok(page.includes('`{braces}` and `<angle>`'));
});

test('the headings are translated, the entries stay English', () => {
  const page = renderPage(versions, 'de', readTexts(siteDir, 'de'));
  assert.match(page, /title: "Versionshinweise"/);
  assert.ok(page.includes('### Das Wichtigste {#1-1-0-highlights}'));
  assert.ok(page.includes('### Behoben {#1-1-0-fixed}'));
  assert.ok(page.includes('### Something else {#1-1-0-something-else}'));
  assert.ok(page.includes('[GitHub-Release]('));
  assert.ok(page.includes('*Die Versionshinweise sind auf Englisch geschrieben.*'));
  assert.ok(page.includes('**Highlights first** even when the file lists them later.'));
});

test('every language translates every text of the page and the footer link', () => {
  for (const locale of LOCALES.filter(l => l !== 'en')) {
    const messages = JSON.parse(readFileSync(path.join(siteDir, 'i18n', locale, 'code.json'), 'utf8'));
    for (const key of [...TRANSLATION_KEYS, 'ci.site.whatsNew']) {
      const message = messages[key]?.message;
      assert.equal(typeof message, 'string', `${locale}: ${key}`);
      assert.ok(message.trim().length > 0, `${locale}: ${key}`);
    }
    for (const key of ['releaseNotes.title', 'releaseNotes.intro', 'releaseNotes.section.Highlights', 'releaseNotes.section.Fixed']) {
      assert.notEqual(messages[key].message, releaseNotes.ENGLISH[key], `${locale}: ${key} is not translated`);
    }
  }
});

test('the pages of every language are written to docs/ and to the translated docs', () => {
  const dir = mkdtempSync(path.join(tmpdir(), 'release-notes-'));
  try {
    mkdirSync(path.join(dir, 'i18n', 'fr'), {recursive: true});
    writeFileSync(path.join(dir, 'i18n', 'fr', 'code.json'), JSON.stringify({'releaseNotes.title': {message: 'Notes de version'}}));
    const files = writeReleaseNotesPages(dir, fixture);
    assert.equal(files.length, LOCALES.length);
    assert.match(readFileSync(path.join(dir, 'docs', 'release-notes.md'), 'utf8'), /title: "Release notes"/);
    const french = readFileSync(path.join(dir, 'i18n', 'fr', 'docusaurus-plugin-content-docs', 'current', 'release-notes.md'), 'utf8');
    assert.match(french, /title: "Notes de version"/);
    // A missing translation falls back to English.
    assert.ok(french.includes('### Highlights {#1-1-0-highlights}'));
  } finally {
    rmSync(dir, {recursive: true, force: true});
  }
});

test('the repository changelog yields its released versions, newest first, with the highlights first', () => {
  const real = parseChangelog(readFileSync(path.join(siteDir, '..', 'CHANGELOG.md'), 'utf8'));
  assert.ok(real.length > 0);
  assert.ok(real.every(v => v.version.toLowerCase() !== 'unreleased'));
  for (const v of real) if (v.sections.some(s => s.title === 'Highlights')) assert.equal(v.sections[0].title, 'Highlights', v.version);
});
