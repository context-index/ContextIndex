// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The versioned documentation (scripts/docs-versions.cjs, scripts/docs-version.mjs, scripts/current-screenshots.cjs). The release step
// is rehearsed on a throwaway copy of a small site, never on this one. Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import versions from '../scripts/docs-versions.cjs';
import screenshots from '../scripts/current-screenshots.cjs';
import releaseNotes from '../scripts/release-notes.cjs';
import {cut} from '../scripts/docs-version.mjs';

const siteDir = path.join(path.dirname(fileURLToPath(import.meta.url)), '..');
const sha = content => createHash('sha256').update(content).digest('hex');
const quiet = () => {};

/**
 * A small site in a temporary folder, laid out like docs-site (the registry is at ../tools/media/screenshots below the site's parent):
 * two pages, a German translation, the generated release-notes page, two screenshots with their registry entries.
 */
function makeSite(options = {}) {
  const root = mkdtempSync(path.join(tmpdir(), 'ci-docs-versions-'));
  const site = path.join(root, 'docs-site');
  const write = (file, content) => {
    mkdirSync(path.dirname(path.join(site, file)), {recursive: true});
    writeFileSync(path.join(site, file), content);
  };
  write('docs/intro.md', '# Intro\n');
  write('docs/guide/page.mdx', 'import Screenshot from "@site/src/components/Screenshot";\n\n<Screenshot name="a/one" alt="One" />\n');
  write('docs/release-notes.md', 'generated\n');
  write('sidebars.ts', "import type {SidebarsConfig} from '@docusaurus/plugin-content-docs';\nconst sidebars: SidebarsConfig = {docs: ['intro', {type: 'category', label: 'Guide', items: ['guide/page']}]};\nexport default sidebars;\n");
  for (const locale of versions.LOCALES.filter(code => code !== 'en')) {
    write(`i18n/${locale}/docusaurus-plugin-content-docs/current/intro.md`, `# Intro ${locale}\n`);
    write(`i18n/${locale}/docusaurus-plugin-content-docs/current/release-notes.md`, 'generated\n');
    write(`i18n/${locale}/docusaurus-plugin-content-docs/current.json`, JSON.stringify({
      'version.label': {message: 'Next', description: 'The label for version current'},
      'sidebar.docs.category.Guide': {message: `Guide ${locale}`, description: 'The label for category Guide'},
    }));
  }
  const images = options.images ?? {'a/one': Buffer.from('image one'), 'a/two': Buffer.from('image two')};
  const shots = [];
  const metadata = {};
  for (const [id, bytes] of Object.entries(images)) {
    const file = `img/docs/${id}.en.light.webp`;
    shots.push({id, variants: {'en.light': {status: 'valid', file, sha256: sha(bytes)}, 'en.dark': {status: 'pending', file: `img/docs/${id}.en.dark.webp`}}});
    metadata[id] = {en: {light: {src: file, width: 800, height: 400, kind: 'detail', marks: []}}};
  }
  write('src/data/screenshots.json', JSON.stringify(metadata));
  write('docs-images.config.json', JSON.stringify({repository: 'example/images', base: 'https://images.example/{repository}/{tag}/', tags: {current: 'docs-next'}}));
  mkdirSync(path.join(root, 'tools/media/screenshots'), {recursive: true});
  writeFileSync(path.join(root, 'tools/media/screenshots/screenshots.registry.json'), JSON.stringify({shots}));
  return {root, site, images, cleanup: () => rmSync(root, {recursive: true, force: true})};
}

const listFiles = dir => readdirSync(dir, {recursive: true}).map(f => String(f).split(path.sep).join('/')).sort();

test('the version of a release is its minor', () => {
  assert.equal(versions.versionNameOf('0.9.0-beta.7'), '0.9');
  assert.equal(versions.versionNameOf('0.9.3'), '0.9');
  assert.equal(versions.versionNameOf('v1.12.0'), '1.12');
  assert.equal(versions.versionNameOf('2.0.0+build.5'), '2.0');
  for (const bad of ['0.9', 'next', '0.9.x', '', 'a.b.c', '1.2.3-']) assert.throws(() => versions.versionNameOf(bad), /not a release version/, bad);
});

test('versions sort newest first by number, not by text', () => {
  assert.deepEqual(['0.9', '0.10', '1.0', '0.2'].sort(versions.compareVersionNames), ['1.0', '0.10', '0.9', '0.2']);
  assert.deepEqual(versions.withVersion(['0.10', '0.9'], '0.9'), ['0.10', '0.9']);
  assert.deepEqual(versions.withVersion(['0.9'], '0.10'), ['0.10', '0.9']);
});

test('the language list is the release notes generator\'s', () => {
  assert.deepEqual(versions.LOCALES, releaseNotes.LOCALES);
});

test('this site cuts no version yet: the docs plugin gets no versioning options and /docs is main', () => {
  assert.deepEqual(versions.checkVersions(siteDir), []);
  if (versions.readVersions(siteDir).length === 0) {
    assert.deepEqual(versions.docsVersionOptions(siteDir, {}), {});
    assert.deepEqual(versions.versionRoutes(siteDir, {}), [{name: 'current', path: '', last: true}]);
  }
});

test('the latest release is /docs, older ones /docs/<name>, main /docs/next; DOCS_ONLY_VERSIONS keeps the latest', () => {
  const {root, site, cleanup} = makeSite();
  try {
    writeFileSync(path.join(site, 'versions.json'), '["0.10", "0.9"]');
    assert.deepEqual(versions.docsVersionOptions(site, {}), {lastVersion: '0.10'});
    assert.deepEqual(versions.versionRoutes(site, {}), [
      {name: 'current', path: 'next', last: false},
      {name: '0.10', path: '', last: true},
      {name: '0.9', path: '0.9', last: false},
    ]);
    assert.deepEqual(versions.docsVersionOptions(site, {DOCS_ONLY_VERSIONS: 'current'}), {lastVersion: '0.10', onlyIncludeVersions: ['0.10', 'current']});
    assert.deepEqual(versions.versionRoutes(site, {DOCS_ONLY_VERSIONS: '0.10'}).map(r => r.name), ['0.10']);
    assert.throws(() => versions.docsVersionOptions(site, {DOCS_ONLY_VERSIONS: '0.8'}), /unknown versions: 0\.8/);
    writeFileSync(path.join(site, 'versions.json'), '{"0.9": 1}');
    assert.throws(() => versions.readVersions(site), /JSON array/);
  } finally {
    cleanup();
  }
});

test('the pages get the path, size and marks of each image from the registry; a variant without a current capture stays null', () => {
  const {root, site, cleanup} = makeSite();
  try {
    const shots = screenshots.readScreenshots('current', 'en', site);
    assert.deepEqual(shots['a/one'].en.light, {src: 'img/docs/a/one.en.light.webp', width: 800, height: 400, kind: 'detail', marks: []});
    assert.equal(shots['a/one'].en.dark, null, 'a pending variant stays null');
    assert.deepEqual(screenshots.readScreenshots('current', 'de', site)['a/one'], {}, 'the name stays known in a language without variants');
    assert.deepEqual(screenshots.countScreenshots('current', site), {total: 4, available: 2, themes: {light: {total: 2, available: 2}, dark: {total: 2, available: 0}}});

    // An outdated capture is not shown, although its image is in the images repository.
    const registryFile = path.join(root, 'tools/media/screenshots/screenshots.registry.json');
    const registry = JSON.parse(readFileSync(registryFile, 'utf8'));
    registry.shots[0].variants['en.light'].status = 'outdated';
    writeFileSync(registryFile, JSON.stringify(registry));
    assert.equal(screenshots.readScreenshots('current', 'en', site)['a/one'].en.light, null);
  } finally {
    cleanup();
  }
});

test('cutting a version copies the pages, the translations, the sidebars and the screenshots, and not the generated release notes', async () => {
  const {site, cleanup} = makeSite();
  try {
    const result = await cut(site, '0.9.0-beta.7', {log: quiet});
    assert.equal(result.name, '0.9');
    assert.equal(result.existed, false);
    assert.deepEqual(listFiles(path.join(site, 'versioned_docs/version-0.9')), ['guide', 'guide/page.mdx', 'intro.md']);
    for (const locale of versions.LOCALES.filter(code => code !== 'en')) {
      assert.deepEqual(listFiles(path.join(site, `i18n/${locale}/docusaurus-plugin-content-docs/version-0.9`)), ['intro.md']);
      const labels = JSON.parse(readFileSync(path.join(site, `i18n/${locale}/docusaurus-plugin-content-docs/version-0.9.json`), 'utf8'));
      assert.equal(labels['version.label'].message, '0.9');
      assert.equal(labels['sidebar.docs.category.Guide'].message, `Guide ${locale}`, 'the sidebar labels are the translations of the cut');
    }
    assert.deepEqual(JSON.parse(readFileSync(path.join(site, 'versions.json'), 'utf8')), ['0.9']);
    assert.deepEqual(JSON.parse(readFileSync(path.join(site, 'versioned_sidebars/version-0.9-sidebars.json'), 'utf8')),
      {docs: ['intro', {type: 'category', label: 'Guide', items: ['guide/page']}]});
    const manifest = JSON.parse(readFileSync(path.join(site, 'versioned_screenshots/version-0.9.json'), 'utf8'));
    assert.equal(manifest.release, '0.9.0-beta.7');
    assert.equal(manifest.shots['a/one'].en.light.sha256, sha('image one'));
    assert.equal(manifest.shots['a/one'].en.dark, null);
    assert.deepEqual(screenshots.readImagesConfig(site).tags, {current: 'docs-next', '0.9': 'docs-next'}, 'the version shows the tag main shows');
    assert.deepEqual(versions.checkVersions(site), []);
    // The current pages are untouched.
    assert.ok(existsSync(path.join(site, 'docs/release-notes.md')));
  } finally {
    cleanup();
  }
});

test('a patch release updates the version of its minor; the next minor is added before it', async () => {
  const {site, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {log: quiet});
    writeFileSync(path.join(site, 'docs/intro.md'), '# Intro, fixed in 0.9.1\n');
    rmSync(path.join(site, 'docs/guide'), {recursive: true});
    const patch = await cut(site, '0.9.1', {log: quiet});
    assert.equal(patch.existed, true);
    assert.deepEqual(versions.readVersions(site), ['0.9']);
    assert.equal(readFileSync(path.join(site, 'versioned_docs/version-0.9/intro.md'), 'utf8'), '# Intro, fixed in 0.9.1\n');
    assert.ok(!existsSync(path.join(site, 'versioned_docs/version-0.9/guide')), 'a page that no longer exists is gone from the version');
    assert.equal(JSON.parse(readFileSync(path.join(site, 'versioned_screenshots/version-0.9.json'), 'utf8')).release, '0.9.1');

    await cut(site, '0.10.0-beta.1', {log: quiet});
    assert.deepEqual(versions.readVersions(site), ['0.10', '0.9']);
    assert.deepEqual(versions.checkVersions(site), []);
  } finally {
    cleanup();
  }
});

test('a dry run writes nothing; without screenshots a cut fails unless it is a rehearsal', async () => {
  const {site, cleanup} = makeSite();
  try {
    const messages = [];
    await cut(site, '0.9.0', {dryRun: true, log: message => messages.push(message)});
    assert.ok(!existsSync(path.join(site, 'versions.json')));
    assert.ok(!existsSync(path.join(site, 'versioned_docs')));
    assert.match(messages.join('\n'), /\[dry run\] Documentation version 0\.9 cut for 0\.9\.0: 2 English files/);

    await assert.rejects(cut(site, '0.9.0', {imagesTag: '../x', log: quiet}), /not a tag name/);
    assert.ok(!existsSync(path.join(site, 'versions.json')), 'a tag that cannot be used stops the cut before it writes');

    writeFileSync(path.join(site, 'src/data/screenshots.json'), '{}');
    await assert.rejects(cut(site, '0.9.0', {log: quiet}), /No screenshot of the registry is valid/);
    await cut(site, '0.9.0', {allowMissingScreenshots: true, log: quiet});
    const manifest = JSON.parse(readFileSync(path.join(site, 'versioned_screenshots/version-0.9.json'), 'utf8'));
    assert.equal(manifest.shots['a/one'].en.light, null);
  } finally {
    cleanup();
  }
});

test('the check finds a missing file and a folder that versions.json does not list', async () => {
  const {site, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {log: quiet});
    rmSync(path.join(site, 'versioned_sidebars/version-0.9-sidebars.json'));
    rmSync(path.join(site, 'i18n/de/docusaurus-plugin-content-docs/version-0.9.json'));
    mkdirSync(path.join(site, 'versioned_docs/version-0.8'));
    writeFileSync(path.join(site, 'docs-images.config.json'), JSON.stringify({tags: {current: 'docs-next', '0.8': 'docs-old'}}));
    const problems = versions.checkVersions(site);
    assert.ok(problems.some(p => /no tag for the images of "0\.9"/.test(p)), problems.join('\n'));
    assert.ok(problems.some(p => /config\.json: "0\.8" is not listed/.test(p)), problems.join('\n'));
    assert.ok(problems.some(p => /missing versioned_sidebars/.test(p)), problems.join('\n'));
    assert.ok(problems.some(p => /missing i18n.de.docusaurus-plugin-content-docs.version-0\.9\.json/.test(p)), problems.join('\n'));
    assert.ok(problems.some(p => /version-0\.8 is not listed in versions\.json/.test(p)), problems.join('\n'));
  } finally {
    cleanup();
  }
});

test('the release notes page is generated into every version, and the generated pages are not committed', async () => {
  const {root, site, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {log: quiet});
    writeFileSync(path.join(root, 'CHANGELOG.md'), '# Changelog\n\n## [0.9.0] - 2030-01-02\n\n### Added\n\n- Something.\n');
    const written = releaseNotes.writeReleaseNotesPages(site);
    assert.equal(written.length, versions.LOCALES.length * 2, 'the current pages and those of version 0.9, in every language');
    for (const file of [
      'versioned_docs/version-0.9/release-notes.md',
      'i18n/de/docusaurus-plugin-content-docs/version-0.9/release-notes.md',
      'docs/release-notes.md',
    ]) assert.match(readFileSync(path.join(site, file), 'utf8'), /## 0\.9\.0 \{#0-9-0\}/, file);
  } finally {
    cleanup();
  }
  const ignored = readFileSync(path.join(siteDir, '.gitignore'), 'utf8').split(/\r?\n/);
  assert.ok(ignored.includes('/versioned_docs/*/release-notes.md'));
  assert.ok(ignored.includes('/i18n/*/docusaurus-plugin-content-docs/version-*/release-notes.md'));
});

test('a version keeps its own images and tag when those of main change', async () => {
  const {root, site, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {imagesTag: 'docs-0.9.0', log: quiet});
    // Next redraws a/one with another size, and loses a/two.
    const metadataFile = path.join(site, 'src/data/screenshots.json');
    const metadata = JSON.parse(readFileSync(metadataFile, 'utf8'));
    metadata['a/one'].en.light.width = 640;
    delete metadata['a/two'];
    writeFileSync(metadataFile, JSON.stringify(metadata));
    const registryFile = path.join(root, 'tools/media/screenshots/screenshots.registry.json');
    const registry = JSON.parse(readFileSync(registryFile, 'utf8'));
    registry.shots.pop();
    writeFileSync(registryFile, JSON.stringify(registry));

    const next = screenshots.readScreenshots('current', 'en', site);
    const version = screenshots.readScreenshots('0.9', 'en', site);
    assert.equal(next['a/one'].en.light.width, 640);
    assert.equal(next['a/two'], undefined);
    assert.equal(version['a/one'].en.light.width, 800);
    assert.equal(version['a/two'].en.light.src, 'img/docs/a/two.en.light.webp');
    assert.equal(version['a/one'].en.light.sha256, undefined, 'the pages do not carry the hashes');
    const {tags} = screenshots.readImagesConfig(site);
    assert.deepEqual(tags, {current: 'docs-next', '0.9': 'docs-0.9.0'});
  } finally {
    cleanup();
  }
});

test('the release step is documented where maintainers look', () => {
  const readme = readFileSync(path.join(siteDir, 'README.md'), 'utf8');
  assert.match(readme, /npm run docs-version -- cut/);
  assert.match(readme, /docs-images\.config\.json/);
});

test('the site size check names where the bytes are', async () => {
  const {measure, groupOf, SCREENSHOTS} = await import('../scripts/check-site-size.mjs');
  assert.equal(groupOf('img/docs/0123456789abcdef.webp'), SCREENSHOTS);
  assert.equal(groupOf('de/img/docs/a/b.de.light.webp'), SCREENSHOTS);
  assert.equal(groupOf('img/brand/favicon.svg'), 'en/other');
  assert.equal(groupOf('docs/user-guide/search/index.html'), 'docs (latest)');
  assert.equal(groupOf('docs/next/user-guide/search.html'), 'docs/next');
  assert.equal(groupOf('docs/0.9/cli.html'), 'docs/0.9');
  assert.equal(groupOf('de/docs/0.10/cli.html'), 'de/docs/0.10');
  assert.equal(groupOf('de/docs/cli.html'), 'de/docs (latest)');
  assert.equal(groupOf('assets/js/main.js'), 'en/other');
  assert.equal(groupOf('de/assets/js/main.js'), 'de/other');
  const {root, cleanup} = makeSite();
  try {
    mkdirSync(path.join(root, 'build/img/docs'), {recursive: true});
    mkdirSync(path.join(root, 'build/docs/next'), {recursive: true});
    writeFileSync(path.join(root, 'build/img/docs/aaaaaaaaaaaaaaaa.webp'), Buffer.alloc(1000));
    writeFileSync(path.join(root, 'build/docs/next/a.html'), Buffer.alloc(200));
    const result = measure(path.join(root, 'build'), groupOf);
    assert.equal(result.total, 1200);
    assert.equal(result.files, 2);
    assert.equal(result.sizes.get('docs/next'), 200);
  } finally {
    cleanup();
  }
});
