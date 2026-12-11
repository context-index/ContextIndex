// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// The links of the shared top bar and footer (src/components/siteLinks.ts). Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {
  PRODUCTION_PERFORMANCE,
  PRODUCTION_WEBSITE,
  REPOSITORY_URL,
  performancePage,
  siteOrigin,
  uiLanguages,
  websitePage,
  websitePages,
} from '../src/components/siteLinks.ts';

test('the website has no language prefix in English and one in every other language', () => {
  assert.equal(websitePage(PRODUCTION_WEBSITE, 'en'), 'https://contextindex.ch/');
  assert.equal(websitePage(PRODUCTION_WEBSITE, 'en', 'how-indexing-works'), 'https://contextindex.ch/how-indexing-works');
  assert.equal(websitePage(PRODUCTION_WEBSITE, 'ar', 'how-indexing-works'), 'https://contextindex.ch/ar/how-indexing-works');
  assert.equal(websitePage(PRODUCTION_WEBSITE, 'de'), 'https://contextindex.ch/de/');
});

test('the performance site has a language prefix in every language, English too', () => {
  assert.equal(performancePage(PRODUCTION_PERFORMANCE, 'en'), 'https://performance.contextindex.ch/en/');
  assert.equal(performancePage(PRODUCTION_PERFORMANCE, 'el'), 'https://performance.contextindex.ch/el/');
});

test('a configured origin is used only when it is a plain https origin', () => {
  assert.equal(siteOrigin('https://staging.example.org', PRODUCTION_WEBSITE), 'https://staging.example.org');
  assert.equal(siteOrigin('https://staging.example.org/', PRODUCTION_WEBSITE), 'https://staging.example.org');
  for (const configured of [undefined, '', 'http://staging.example.org', 'https://staging.example.org/docs', 'https://a:b@staging.example.org', 'https://staging.example.org/?x=1', 'not a url', 42]) {
    assert.equal(siteOrigin(configured, PRODUCTION_WEBSITE), PRODUCTION_WEBSITE, String(configured));
  }
});

test('the language menu lists the nine languages of the site in the website\'s order, each with its flag', () => {
  assert.deepEqual(
    uiLanguages.map(language => language.code),
    ['en', 'de', 'ar', 'tr', 'fr', 'es', 'it', 'pt', 'el'],
  );
  const config = readFileSync(new URL('../docusaurus.config.ts', import.meta.url), 'utf8');
  const locales = JSON.parse(config.match(/const LOCALES = (\[[^\]]+\])/)[1].replaceAll("'", '"'));
  assert.deepEqual([...locales].sort(), uiLanguages.map(language => language.code).sort());
  for (const {flag} of uiLanguages) readFileSync(new URL(`../static/img/flags/${flag}.svg`, import.meta.url));
});

test('the top bar links the download page of the website in the language of the page and the public repository', () => {
  assert.equal(websitePage(PRODUCTION_WEBSITE, 'en', websitePages.download), 'https://contextindex.ch/download');
  assert.equal(websitePage(PRODUCTION_WEBSITE, 'ar', websitePages.download), 'https://contextindex.ch/ar/download');
  assert.equal(REPOSITORY_URL, 'https://github.com/context-index/ContextIndex');
  for (const code of ['ar', 'de', 'el', 'es', 'fr', 'it', 'pt', 'tr']) {
    const messages = JSON.parse(readFileSync(new URL(`../i18n/${code}/code.json`, import.meta.url), 'utf8'));
    for (const id of ['ci.site.download', 'ci.site.github']) assert.ok(messages[id]?.message, `${code}: ${id}`);
  }
});
