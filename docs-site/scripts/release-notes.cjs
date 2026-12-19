// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
'use strict';
/*
 * The "Release notes" page of the documentation site (docs/release-notes, every language), generated from ../CHANGELOG.md whenever the
 * site's configuration loads (docusaurus.config.ts: start and build), so the page never needs a hand edit. The generated files are not
 * committed (.gitignore). Run by hand: node scripts/release-notes.cjs
 *
 * The rules are those of scripts/release/changelog-notes.sh (the GitHub release notes): a version is the section from
 * "## [X.Y.Z] - YYYY-MM-DD" up to the next "## [", its "### Highlights" come first. [Unreleased] and empty sections are left out. The
 * entries stay English in every language; the title, the introduction and the section headings come from i18n/<code>/code.json
 * (keys releaseNotes.*). Every version has a stable anchor (#0-9-0-beta-3) and a link to its GitHub release; newest first, in the order
 * of the changelog.
 */
const fs = require('node:fs');
const path = require('node:path');
const {readVersions, docsDir, localeDocsDir} = require('./docs-versions.cjs');

const REPOSITORY_URL = 'https://github.com/context-index/ContextIndex';
const DOC_ID = 'release-notes';
const LOCALES = ['en', 'de', 'fr', 'es', 'it', 'pt', 'tr', 'el', 'ar'];
const DATE_LOCALES = {en: 'en-GB', de: 'de-CH', fr: 'fr', es: 'es', it: 'it', pt: 'pt', tr: 'tr', el: 'el', ar: 'ar'};

/** The standard sections of Keep a Changelog (and the Highlights), in English: the fallback of every translation. */
const SECTIONS = ['Highlights', 'Added', 'Changed', 'Deprecated', 'Removed', 'Fixed', 'Security', 'Unreleased'];

/** The English texts of the page; the other languages translate them in i18n/<code>/code.json. */
const ENGLISH = {
  'releaseNotes.title': 'Release notes',
  'releaseNotes.description': 'Every version of ContextIndex with its highlights and all changes, newest first.',
  'releaseNotes.intro':
    'Every version of ContextIndex with its highlights and all changes, newest first. Each version links to its GitHub release with the downloads; the application shows the notes of the installed version under *Release notes*.',
  'releaseNotes.englishOnly': 'The release notes are written in English.',
  'releaseNotes.githubRelease': 'GitHub release',
  'releaseNotes.empty': 'No version has been released yet.',
  ...Object.fromEntries(SECTIONS.map(section => [`releaseNotes.section.${section}`, section])),
};

/** The keys every language must translate (checked by tests/release-notes.test.mjs). */
const TRANSLATION_KEYS = Object.keys(ENGLISH);

/** A stable anchor of a version or heading: lower case, every run of other characters a hyphen ("0.9.0-beta.3" → "0-9-0-beta-3"). */
function anchor(text) {
  return text.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '');
}

/**
 * The versions of a changelog, in file order: {version, date, sections: [{title, body}], preamble}. [Unreleased] is skipped, and so is
 * a version without any text (changelog-notes.sh refuses to release one).
 */
function parseChangelog(text) {
  const lines = text.replace(/\r\n?/g, '\n').split('\n');
  const versions = [];
  let current = null;
  let section = null;
  const flush = () => {
    if (!current) return;
    current.preamble = current.preamble.join('\n').trim();
    current.sections = current.sections.map(s => ({title: s.title, body: s.body.join('\n').trim()})).filter(s => s.body.length > 0);
    if (!current.unreleased && (current.preamble.length > 0 || current.sections.length > 0)) versions.push(current);
  };
  for (const line of lines) {
    const heading = /^## \[([^\]]+)\](?:\s*-\s*(\S+))?/.exec(line);
    if (heading) {
      flush();
      const version = heading[1].trim();
      current = {version, date: heading[2] ?? null, unreleased: version.toLowerCase() === 'unreleased', preamble: [], sections: []};
      section = null;
      continue;
    }
    if (!current) continue;
    if (/^## /.test(line)) {
      // Another second-level heading (e.g. link references below the versions) ends the version.
      flush();
      current = null;
      continue;
    }
    const sub = /^### (.+?)\s*$/.exec(line);
    if (sub) {
      section = {title: sub[1], body: []};
      current.sections.push(section);
      continue;
    }
    (section ? section.body : current.preamble).push(line);
  }
  flush();
  for (const v of versions) {
    // The plain-language highlights lead the release (docs/RELEASING.md); the page keeps that order even when the file does not.
    const index = v.sections.findIndex(s => s.title === 'Highlights');
    if (index > 0) v.sections.unshift(...v.sections.splice(index, 1));
  }
  return versions;
}

/**
 * Links relative to the repository ("docs/RELEASING.md#…") point to the file on GitHub: the site has no such page. Code spans and code
 * blocks stay as written.
 */
function absoluteLinks(markdown) {
  return markdown.replace(/(`+)[\s\S]*?\1|\]\(([^)\s]+)\)/g, (match, code, target) => {
    if (code !== undefined || target === undefined) return match;
    if (/^([a-z][a-z0-9+.-]*:|#|\/)/i.test(target)) return match;
    return `](${REPOSITORY_URL}/blob/main/${target.replace(/^\.\//, '')})`;
  });
}

/** The translations of one language (English for missing keys and for English itself). */
function readTexts(siteDir, locale) {
  if (locale === 'en') return {...ENGLISH};
  const file = path.join(siteDir, 'i18n', locale, 'code.json');
  let messages = {};
  try {
    messages = JSON.parse(fs.readFileSync(file, 'utf8'));
  } catch {
    // No translations: English.
  }
  const texts = {...ENGLISH};
  for (const key of TRANSLATION_KEYS) {
    const message = messages[key]?.message;
    if (typeof message === 'string' && message.trim().length > 0) texts[key] = message;
  }
  return texts;
}

function formatDate(date, locale) {
  if (!date || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return date ?? '';
  const value = new Date(`${date}T00:00:00Z`);
  if (Number.isNaN(value.getTime())) return date;
  return new Intl.DateTimeFormat(DATE_LOCALES[locale] ?? locale, {dateStyle: 'long', timeZone: 'UTC'}).format(value);
}

const yamlString = text => JSON.stringify(text);

/** The Markdown page (CommonMark, not MDX: the entries may contain braces and angle brackets) of one language. */
function renderPage(versions, locale, texts) {
  const out = [
    '---',
    `title: ${yamlString(texts['releaseNotes.title'])}`,
    `description: ${yamlString(texts['releaseNotes.description'])}`,
    'mdx:',
    '  format: md',
    'toc_max_heading_level: 2',
    '---',
    '',
    '<!-- Generated from CHANGELOG.md by docs-site/scripts/release-notes.cjs at every build. Do not edit: edit CHANGELOG.md. -->',
    '',
    texts['releaseNotes.intro'],
    '',
  ];
  if (locale !== 'en') out.push(`*${texts['releaseNotes.englishOnly']}*`, '');
  if (versions.length === 0) out.push(texts['releaseNotes.empty'], '');
  for (const v of versions) {
    const id = anchor(v.version);
    out.push(`## ${v.version} {#${id}}`, '');
    const meta = [];
    if (v.date) meta.push(`**${formatDate(v.date, locale)}**`);
    meta.push(`[${texts['releaseNotes.githubRelease']}](${REPOSITORY_URL}/releases/tag/v${encodeURI(v.version)})`);
    out.push(meta.join(' · '), '');
    if (v.preamble) out.push(absoluteLinks(v.preamble), '');
    for (const s of v.sections) {
      const title = texts[`releaseNotes.section.${s.title}`] ?? s.title;
      out.push(`### ${title} {#${id}-${anchor(s.title) || 'section'}}`, '', absoluteLinks(s.body), '');
    }
  }
  return out.join('\n').replace(/\n{3,}/g, '\n\n').trimEnd() + '\n';
}

/**
 * Where the page of a language goes: docs/ for English, the translated docs of the language otherwise; for a cut version of the
 * documentation (docs-versions.cjs) below versioned_docs/ and the version folders of i18n. A version has the page too (its sidebar
 * lists it), and the page always lists every release, not only those up to the version.
 */
function pagePath(siteDir, locale, version = 'current') {
  if (version !== 'current') return path.join(locale === 'en' ? docsDir(siteDir, version) : localeDocsDir(siteDir, locale, version), `${DOC_ID}.md`);
  return locale === 'en'
    ? path.join(siteDir, 'docs', `${DOC_ID}.md`)
    : path.join(siteDir, 'i18n', locale, 'docusaurus-plugin-content-docs', 'current', `${DOC_ID}.md`);
}

/** Writes the page of every language, in the current docs and in every cut version, from the changelog (default: the repository's CHANGELOG.md); returns the files written. */
function writeReleaseNotesPages(siteDir, changelog = path.join(siteDir, '..', 'CHANGELOG.md')) {
  const versions = parseChangelog(fs.readFileSync(changelog, 'utf8'));
  const written = [];
  for (const locale of LOCALES) {
    const page = renderPage(versions, locale, readTexts(siteDir, locale));
    for (const docsVersion of ['current', ...readVersions(siteDir)]) {
      const file = pagePath(siteDir, locale, docsVersion);
      fs.mkdirSync(path.dirname(file), {recursive: true});
      // Unchanged pages are not rewritten: the development server would rebuild for nothing.
      if (!fs.existsSync(file) || fs.readFileSync(file, 'utf8') !== page) fs.writeFileSync(file, page, 'utf8');
      written.push(file);
    }
  }
  return written;
}

module.exports = {
  DOC_ID,
  LOCALES,
  ENGLISH,
  TRANSLATION_KEYS,
  anchor,
  parseChangelog,
  absoluteLinks,
  readTexts,
  renderPage,
  pagePath,
  writeReleaseNotesPages,
};

if (require.main === module) {
  for (const file of writeReleaseNotesPages(path.join(__dirname, '..'))) console.log(path.relative(process.cwd(), file));
}
