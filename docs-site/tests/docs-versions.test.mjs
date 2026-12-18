// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The versioned documentation (scripts/docs-versions.cjs, scripts/docs-version.mjs, scripts/current-screenshots.cjs). The release step
// is rehearsed on a throwaway copy of a small site, never on this one. Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync} from 'node:fs';
import {spawnSync} from 'node:child_process';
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
    mkdirSync(path.dirname(path.join(site, 'screenshots', file)), {recursive: true});
    writeFileSync(path.join(site, 'screenshots', file), bytes);
    shots.push({id, variants: {'en.light': {status: 'valid', file, sha256: sha(bytes)}, 'en.dark': {status: 'pending', file: `img/docs/${id}.en.dark.webp`}}});
    metadata[id] = {en: {light: {src: file, width: 800, height: 400, kind: 'detail', marks: []}}};
  }
  write('src/data/screenshots.json', JSON.stringify(metadata));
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

test('images are served by content: the same bytes are one file, whatever their name', () => {
  const a = sha('same');
  assert.equal(versions.servedPath(a), `img/docs/${a.slice(0, 16)}.webp`);
  assert.equal(versions.versionImagePath(a), `versions/${a.slice(0, 16)}.webp`);
  assert.throws(() => versions.servedPath('abc'), /Not a SHA-256/);
  const {site, cleanup} = makeSite({images: {'a/one': Buffer.from('same'), 'b/copy': Buffer.from('same')}});
  try {
    const current = screenshots.readScreenshots('en', site);
    assert.equal(current.available.length, 1, 'two names with the same content are published once');
    assert.equal(current.data['a/one'].en.light.src, versions.servedPath(a));
    assert.equal(current.data['b/copy'].en.light.src, versions.servedPath(a));
    assert.equal(current.data['a/one'].en.dark, null, 'a pending variant stays null');
    assert.equal(screenshots.readScreenshots('en', site, true).data['a/one'].en.light.src, 'img/docs/a/one.en.light.webp', 'the development server serves the files as they are');
  } finally {
    cleanup();
  }
});

test('cutting a version copies the pages, the translations, the sidebars and the screenshots, and not the generated release notes', async () => {
  const {site, cleanup} = makeSite();
  try {
    const result = await cut(site, '0.9.0-beta.7', {screenshotsRef: 'abc1234', log: quiet});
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
    assert.equal(manifest.screenshotsTag, 'docs-screenshots-0.9');
    assert.equal(manifest.screenshotsCommit, 'abc1234');
    assert.equal(manifest.shots['a/one'].en.light.sha256, sha('image one'));
    assert.equal(manifest.shots['a/one'].en.dark, null);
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
    await cut(site, '0.9.0', {screenshotsRef: 'abc1234', log: quiet});
    writeFileSync(path.join(site, 'docs/intro.md'), '# Intro, fixed in 0.9.1\n');
    rmSync(path.join(site, 'docs/guide'), {recursive: true});
    const patch = await cut(site, '0.9.1', {screenshotsRef: 'def5678', log: quiet});
    assert.equal(patch.existed, true);
    assert.deepEqual(versions.readVersions(site), ['0.9']);
    assert.equal(readFileSync(path.join(site, 'versioned_docs/version-0.9/intro.md'), 'utf8'), '# Intro, fixed in 0.9.1\n');
    assert.ok(!existsSync(path.join(site, 'versioned_docs/version-0.9/guide')), 'a page that no longer exists is gone from the version');
    assert.equal(JSON.parse(readFileSync(path.join(site, 'versioned_screenshots/version-0.9.json'), 'utf8')).release, '0.9.1');

    await cut(site, '0.10.0-beta.1', {screenshotsRef: 'abc1234', log: quiet});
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
    await cut(site, '0.9.0', {dryRun: true, screenshotsRef: 'abc1234', log: message => messages.push(message)});
    assert.ok(!existsSync(path.join(site, 'versions.json')));
    assert.ok(!existsSync(path.join(site, 'versioned_docs')));
    assert.match(messages.join('\n'), /\[dry run\] Documentation version 0\.9 cut for 0\.9\.0: 2 English files/);

    rmSync(path.join(site, 'screenshots'), {recursive: true});
    await assert.rejects(cut(site, '0.9.0', {screenshotsRef: 'abc1234', log: quiet}), /No screenshot is available/);
    await cut(site, '0.9.0', {screenshotsRef: 'abc1234', allowMissingScreenshots: true, log: quiet});
    const manifest = JSON.parse(readFileSync(path.join(site, 'versioned_screenshots/version-0.9.json'), 'utf8'));
    assert.equal(manifest.shots['a/one'].en.light, null);
  } finally {
    cleanup();
  }
});

test('the check finds a missing file and a folder that versions.json does not list', async () => {
  const {site, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {screenshotsRef: 'abc1234', log: quiet});
    rmSync(path.join(site, 'versioned_sidebars/version-0.9-sidebars.json'));
    rmSync(path.join(site, 'i18n/de/docusaurus-plugin-content-docs/version-0.9.json'));
    mkdirSync(path.join(site, 'versioned_docs/version-0.8'));
    const problems = versions.checkVersions(site);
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
    await cut(site, '0.9.0', {screenshotsRef: 'abc1234', log: quiet});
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

test('a version shares every image whose content did not change and needs only the others', async () => {
  const {site, images, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {screenshotsRef: 'abc1234', log: quiet});
    const unchanged = screenshots.readVersionScreenshots('0.9', 'en', site);
    assert.equal(unchanged.missing, 0);
    assert.deepEqual(unchanged.available.map(item => item.to).sort(), [sha(images['a/one']), sha(images['a/two'])].map(versions.servedPath).sort());

    // Next gets a new image for a/one: the old one is not part of the current files any more.
    const next = Buffer.from('image one, redrawn');
    const registryFile = path.join(path.dirname(site), 'tools/media/screenshots/screenshots.registry.json');
    const registry = JSON.parse(readFileSync(registryFile, 'utf8'));
    registry.shots[0].variants['en.light'].sha256 = sha(next);
    writeFileSync(registryFile, JSON.stringify(registry));
    writeFileSync(path.join(site, 'screenshots/img/docs/a/one.en.light.webp'), next);

    const changed = screenshots.readVersionScreenshots('0.9', 'en', site);
    assert.equal(changed.missing, 1, 'the image of a/one as it was cut is gone from the current files');
    assert.equal(changed.data['a/one'].en.light, null, 'its page shows the notice until the image is fetched');
    assert.equal(changed.data['a/two'].en.light.src, versions.servedPath(sha(images['a/two'])));

    // The fetched image (scripts/fetch-version-screenshots.mjs) is found by its content, and served at the same path as everywhere else.
    mkdirSync(path.join(site, 'screenshots/versions'), {recursive: true});
    writeFileSync(path.join(site, 'screenshots', versions.versionImagePath(sha(images['a/one']))), images['a/one']);
    const fetched = screenshots.readVersionScreenshots('0.9', 'en', site);
    assert.equal(fetched.missing, 0);
    assert.equal(fetched.data['a/one'].en.light.src, versions.servedPath(sha(images['a/one'])));
    assert.equal(fetched.data['a/one'].en.light.width, 800);

    // A corrupt copy is not accepted.
    writeFileSync(path.join(site, 'screenshots', versions.versionImagePath(sha(images['a/one']))), 'tampered');
    assert.equal(screenshots.readVersionScreenshots('0.9', 'en', site).missing, 1);
  } finally {
    cleanup();
  }
});

test('two versions and Next that show the same image publish it once', async () => {
  const {site, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {screenshotsRef: 'abc1234', log: quiet});
    await cut(site, '0.10.0', {screenshotsRef: 'abc1234', log: quiet});
    const published = new Map();
    const lists = [screenshots.readScreenshots('en', site).available, ...['0.9', '0.10'].map(name => screenshots.readVersionScreenshots(name, 'en', site).available)];
    for (const list of lists) for (const {from, to} of list) published.set(to, from);
    assert.equal(published.size, 2, 'two distinct images, however many versions show them');
  } finally {
    cleanup();
  }
});

test('the release step is documented where maintainers look', () => {
  const readme = readFileSync(path.join(siteDir, 'README.md'), 'utf8');
  assert.match(readme, /npm run docs-version -- cut/);
  assert.match(readme, /docs-screenshots-<version>/);
});

test('fetch-version-screenshots takes the images that changed since the cut from the version\'s tag and checks their content', async () => {
  const {site, images, cleanup} = makeSite();
  try {
    await cut(site, '0.9.0', {screenshotsRef: 'abc1234', log: quiet});
    // The script finds its site from its own location: rehearse with a copy of the scripts inside the throwaway site.
    cpSync(path.join(siteDir, 'scripts'), path.join(site, 'scripts'), {recursive: true});
    const git = (...args) => {
      const result = spawnSync('git', args, {cwd: site, encoding: 'utf8'});
      assert.equal(result.status, 0, `git ${args.join(' ')}: ${result.stderr}`);
      return result.stdout.trim();
    };
    const fetchImages = () => spawnSync(process.execPath, ['scripts/fetch-version-screenshots.mjs', '--strict'], {cwd: site, encoding: 'utf8'});
    const target = path.join(site, 'screenshots', versions.versionImagePath(sha(images['a/one'])));

    // The branch docs-screenshots as it was at the cut: img/docs/<name>.<lang>.<theme>.webp at its root, tagged for the version.
    git('init', '-q');
    git('config', 'user.email', 'docs@example.invalid');
    git('config', 'user.name', 'Docs test');
    git('config', 'commit.gpgsign', 'false');
    mkdirSync(path.join(site, 'img/docs/a'), {recursive: true});
    writeFileSync(path.join(site, 'img/docs/a/one.en.light.webp'), images['a/one']);
    git('add', 'img/docs/a/one.en.light.webp');
    git('commit', '-q', '-m', 'cut');
    git('tag', versions.screenshotsTag('0.9'));

    // Next redraws a/one: the version needs its old image.
    const registryFile = path.join(path.dirname(site), 'tools/media/screenshots/screenshots.registry.json');
    const registry = JSON.parse(readFileSync(registryFile, 'utf8'));
    const redrawn = Buffer.from('image one, redrawn');
    registry.shots[0].variants['en.light'].sha256 = sha(redrawn);
    writeFileSync(registryFile, JSON.stringify(registry));
    writeFileSync(path.join(site, 'screenshots/img/docs/a/one.en.light.webp'), redrawn);
    assert.equal(screenshots.readVersionScreenshots('0.9', 'en', site).missing, 1);

    const done = fetchImages();
    assert.equal(done.status, 0, done.stdout + done.stderr);
    assert.match(done.stdout, /Version 0\.9: fetched 1 of 1 images/);
    assert.deepEqual(readFileSync(target), images['a/one']);
    assert.equal(screenshots.readVersionScreenshots('0.9', 'en', site).missing, 0);
    assert.match(fetchImages().stdout, /Version 0\.9: all 2 screenshots are available/, 'a second run has nothing to fetch');

    // The tag no longer holds the recorded content: nothing is accepted, and CI (--strict) fails.
    rmSync(target);
    writeFileSync(path.join(site, 'img/docs/a/one.en.light.webp'), 'something else');
    git('commit', '-q', '-a', '-m', 'other content');
    git('tag', '-f', versions.screenshotsTag('0.9'));
    const failed = fetchImages();
    assert.equal(failed.status, 1, failed.stdout);
    assert.match(failed.stdout, /not in refs\/tags\/docs-screenshots-0\.9 with the recorded content/);
    assert.ok(!existsSync(target));
  } finally {
    cleanup();
  }
});

test('the site size check names where the bytes are', async () => {
  const {measure, groupOf} = await import('../scripts/check-site-size.mjs');
  assert.equal(groupOf('img/docs/0123456789abcdef.webp'), 'images (shared by all versions)');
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
