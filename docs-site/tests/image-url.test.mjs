// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The addresses of the screenshots (src/components/imageUrl.ts) and the checks around them (scripts/check-docs-images.mjs at the top of
// the repository, scripts/docs-pages.mjs, scripts/check-built-images.mjs). No build and no network. Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {imageBase, imageUrl} from '../src/components/imageUrl.ts';
import screenshots from '../scripts/current-screenshots.cjs';
import versions from '../scripts/docs-versions.cjs';
import {screenshotsOf} from '../scripts/docs-pages.mjs';
import {builtFile, problemsOf} from '../scripts/check-built-images.mjs';
import {check} from '../../scripts/check-docs-images.mjs';
import {findingsIn, readTerms, webpProblems} from '../../scripts/docs-images/scan-images.mjs';
import {release} from '../../scripts/docs-images/release-images.mjs';

const siteDir = path.join(path.dirname(fileURLToPath(import.meta.url)), '..');
const config = {
  repository: 'context-index/contextindex-docs-screenshots',
  base: 'https://raw.githubusercontent.com/{repository}/{tag}/',
  tags: {current: 'docs-0.10.0-beta.1', '0.9': 'docs-0.9.0-beta.7'},
};

test('every registered name has an address, in every language and theme', () => {
  const registry = JSON.parse(readFileSync(screenshots.registryPath, 'utf8'));
  const base = imageBase(config, '0.9');
  assert.equal(base, 'https://raw.githubusercontent.com/context-index/contextindex-docs-screenshots/docs-0.9.0-beta.7/');
  const seen = new Set();
  for (const {id} of registry.shots) {
    for (const language of versions.LOCALES) {
      for (const theme of ['light', 'dark']) {
        const file = `img/docs/${id}.${language}.${theme}.webp`;
        const url = imageUrl(base, file);
        assert.equal(url, base + file);
        assert.equal(new URL(url).href, url, 'the browser requests the address as it is written');
        seen.add(url);
      }
    }
  }
  assert.equal(seen.size, registry.shots.length * versions.LOCALES.length * 2);
});

test('special characters are encoded per path segment', () => {
  const base = imageBase(config, 'current');
  const cases = {
    'a b/c': 'a%20b/c', 'c#/x': 'c%23/x', 'what?/x': 'what%3F/x', '100%/x': '100%25/x', 'a&b/c+d': 'a%26b/c%2Bd',
    'café/größe': 'caf%C3%A9/gr%C3%B6%C3%9Fe', 'بحث/صفحة': encodeURIComponent('بحث') + '/' + encodeURIComponent('صفحة'), 'flat': 'flat', 'a/b/c': 'a/b/c',
  };
  for (const [name, encoded] of Object.entries(cases)) {
    const url = imageUrl(base, `img/docs/${name}.ar.dark.webp`);
    assert.equal(url, `${base}img/docs/${encoded}.ar.dark.webp`);
    assert.equal(new URL(url).search + new URL(url).hash, '');
    assert.equal(decodeURIComponent(new URL(url).pathname).endsWith(`/img/docs/${name}.ar.dark.webp`), true);
  }
});

test('what is not a screenshot path has no address', () => {
  const base = imageBase(config, 'current');
  for (const bad of ['', 'img/docs/', '/img/docs/a.en.light.webp', 'https://example.org/a.en.light.webp', 'img/docs/../a.en.light.webp', 'img/docs/a/../../b.en.light.webp',
    'img/docs/a\\b.en.light.webp', 'img/docs/a//b.en.light.webp', 'img/docs/a.en.blue.webp', 'img/docs/a.light.webp', 'img/docs/a.en.light.svg', 'other/a.en.light.webp']) {
    assert.throws(() => imageUrl(base, bad), /Not the path of a documentation screenshot/, bad);
  }
});

test('another host, repository or tag is a change of the configuration only', () => {
  const file = 'img/docs/search/page.en.light.webp';
  const at = change => imageUrl(imageBase({...config, ...change}, 'current'), file);
  assert.equal(at({base: 'https://cdn.jsdelivr.net/gh/{repository}@{tag}/'}), `https://cdn.jsdelivr.net/gh/context-index/contextindex-docs-screenshots@docs-0.10.0-beta.1/${file}`);
  assert.equal(at({base: 'https://{owner}.github.io/{name}/'}), `https://context-index.github.io/contextindex-docs-screenshots/${file}`);
  assert.equal(at({repository: 'context-index/pictures'}), `https://raw.githubusercontent.com/context-index/pictures/docs-0.10.0-beta.1/${file}`);
});

test('a configuration that cannot work is refused', () => {
  const bad = (change, message, version = 'current') => assert.throws(() => imageBase({...config, ...change}, version), message);
  bad({repository: 'no-owner'}, /"repository" must be/);
  bad({repository: 'a/b/c'}, /"repository" must be/);
  bad({repository: 'a/..'}, /"repository" must be/);
  bad({base: 'http://example.org/{tag}/'}, /https address/);
  bad({base: 'https://example.org/{tag}'}, /ends in a slash/);
  bad({base: 'https://example.org/{unknown}/'}, /https address/);
  bad({base: 'https://example.org/?x={tag}/'}, /https address/);
  for (const tag of ['', '-x', 'a/b', 'a b', '..', 'a..b']) bad({tags: {current: tag}}, /not a tag name/);
  bad({}, /no entry for the documentation version "0\.8"/, '0.8');
  bad({}, /no entry/, 'constructor');
});

test('the configuration of this site is valid for every version', () => {
  const images = screenshots.readImagesConfig(siteDir);
  for (const version of ['current', ...versions.readVersions(siteDir)]) assert.match(imageBase(images, version), /^https:\/\/.+\/$/);
});

test('the addresses are built in one place', () => {
  const sources = readdirSync(path.join(siteDir, 'src'), {recursive: true}).map(String).filter(file => /\.(tsx?|css)$/.test(file) && !file.endsWith('imageUrl.ts'));
  for (const file of [...sources.map(name => path.join('src', name)), 'docusaurus.config.ts']) {
    assert.doesNotMatch(readFileSync(path.join(siteDir, file), 'utf8'), /raw\.githubusercontent|jsdelivr|['"`]img\/docs/, file);
  }
});

test('the failure text of a screenshot is translated into every language', () => {
  const component = readFileSync(path.join(siteDir, 'src/components/Screenshot.tsx'), 'utf8');
  const english = /id="docs\.screenshot\.failed">([^<]+)</.exec(component)[1];
  for (const locale of versions.LOCALES.filter(code => code !== 'en')) {
    const message = JSON.parse(readFileSync(path.join(siteDir, `i18n/${locale}/code.json`), 'utf8'))['docs.screenshot.failed']?.message;
    assert.ok(message && message !== english, locale);
  }
});

test('the screenshots of a page: every element, not the examples in code', () => {
  const page = [
    "<Screenshot name=\"a/one\" alt=\"One > two, pending\" marks={[{n: 1, region: 'x'}]} />",
    '<Screenshot\n  pending\n  name="a/two"\n  alt="Two" />',
    '<Screenshot name={variable} alt="Three" />',
    '```mdx\n<Screenshot name="in/fence" alt="" />\n```',
    'Use `<Screenshot name="<area>/<shot>" />` here.',
  ].join('\n\n');
  assert.deepEqual(screenshotsOf(page), [{name: 'a/one', pending: false}, {name: 'a/two', pending: true}, {name: null, pending: false}]);
});

/** A checkout with one page, one version and the two captures of a/one; `change` edits its parts before they are written. */
function makeCheckout(change = () => {}) {
  const root = mkdtempSync(path.join(tmpdir(), 'ci-docs-images-test-'));
  const write = (file, content) => {
    mkdirSync(path.dirname(path.join(root, file)), {recursive: true});
    writeFileSync(path.join(root, file), typeof content === 'string' || Buffer.isBuffer(content) ? content : JSON.stringify(content));
  };
  const parts = {page: '<Screenshot name="a/one" alt="One" />\n', metadata: {'a/one': {en: {}}}, variants: {}, version: {}, images: {}, config: {...config, tags: {current: 'docs-1', '0.9': 'docs-1'}}};
  for (const theme of ['light', 'dark']) {
    const file = `img/docs/a/one.en.${theme}.webp`;
    const sha256 = createHash('sha256').update(theme).digest('hex');
    parts.images[file] = Buffer.from(theme);
    parts.variants[`en.${theme}`] = {status: 'valid', file, sha256};
    parts.metadata['a/one'].en[theme] = {src: file, width: 10, height: 5, kind: 'detail', marks: []};
    parts.version[theme] = {file, sha256, width: 10, height: 5};
  }
  parts.shots = [{id: 'a/one', variants: parts.variants}];
  change(parts);
  write('docs-site/docs/page.mdx', parts.page);
  write('docs-site/versioned_docs/version-0.9/page.mdx', '<Screenshot name="a/one" alt="One" />\n');
  write('docs-site/versions.json', ['0.9']);
  write('docs-site/versioned_screenshots/version-0.9.json', {shots: {'a/one': {en: parts.version}}});
  write('docs-site/docs-images.config.json', parts.config);
  write('docs-site/src/data/screenshots.json', parts.metadata);
  write('tools/media/screenshots/screenshots.registry.json', {shots: parts.shots});
  mkdirSync(path.join(root, 'images/img/docs'), {recursive: true});
  for (const [file, bytes] of Object.entries(parts.images)) write(`images/${file}`, bytes);
  return root;
}

function checked(change, options = {}) {
  const root = makeCheckout(change);
  try {
    return check(root, {images: path.join(root, 'images'), ...options});
  } finally {
    rmSync(root, {recursive: true, force: true});
  }
}

test('check-docs-images accepts a consistent checkout', () => {
  const {errors, warnings} = checked();
  assert.deepEqual(errors, []);
  assert.deepEqual(warnings, []);
});

test('check-docs-images finds a name that is not registered, and one without an image', () => {
  assert.match(checked(parts => { parts.page = '<Screenshot name="a/typo" alt="" />'; }).errors.join(), /docs\/page\.mdx: "a\/typo" is not a registered screenshot/);
  assert.deepEqual(checked(parts => { parts.page = '<Screenshot name="a/planned" alt="" pending />'; }).errors, []);
  const missing = parts => {
    parts.page = '<Screenshot name="b/new" alt="" />';
    parts.shots.push({id: 'b/new', variants: {'en.light': {status: 'missing', file: 'img/docs/b/new.en.light.webp'}}});
  };
  assert.match(checked(missing).errors.join(), /"b\/new" has no image yet/);
  const allowed = checked(missing, {allowMissing: true});
  assert.deepEqual(allowed.errors, []);
  assert.match(allowed.warnings.join(), /"b\/new" has no image yet/);
});

test('check-docs-images finds an image that is absent, differs, or differs only in case', () => {
  const light = 'img/docs/a/one.en.light.webp';
  assert.match(checked(parts => { delete parts.images[light]; }).errors.join(), /one\.en\.light\.webp: not in/);
  assert.match(checked(parts => { parts.images[light] = Buffer.from('other'); }).errors.join(), /another image than the registry/);
  assert.match(checked(parts => { delete parts.images[light]; parts.images['img/docs/a/One.en.light.webp'] = Buffer.from('light'); }).errors.join(), /one\.en\.light\.webp: not in/);
});

test('check-docs-images finds entries that cannot be shown, and two versions that need different images of one tag', () => {
  assert.match(checked(parts => { parts.metadata['a/one'].en.light.height = 0; }).errors.join(), /has no width and height/);
  const redrawn = parts => { parts.variants['en.light'].sha256 = createHash('sha256').update('new').digest('hex'); parts.images['img/docs/a/one.en.light.webp'] = Buffer.from('new'); };
  assert.match(checked(redrawn).errors.join(), /a tag of its own/);
  assert.deepEqual(checked(parts => { redrawn(parts); parts.config.tags.current = 'docs-2'; }).errors, []);
});

test('check-docs-images looks every image up in its tag of the images repository', () => {
  const listed = [];
  const remote = files => (repository, tag) => { listed.push(`${repository}@${tag}`); return new Set(files); };
  assert.deepEqual(checked(undefined, {remote: remote(['img/docs/a/one.en.light.webp', 'img/docs/a/one.en.dark.webp', 'README.md'])}).errors, []);
  assert.deepEqual(listed, ['context-index/contextindex-docs-screenshots@docs-1'], 'each tag is listed once');
  assert.match(checked(undefined, {remote: remote(['img/docs/a/one.en.light.webp'])}).errors.join(), /one\.en\.dark\.webp: not in the tag docs-1/);
});

test('the check of the built pages serves files like GitHub Pages and nothing outside the build', () => {
  const build = mkdtempSync(path.join(tmpdir(), 'ci-docs-built-'));
  try {
    mkdirSync(path.join(build, 'docs/0.9'), {recursive: true});
    writeFileSync(path.join(build, 'docs/0.9.html'), 'version');
    writeFileSync(path.join(build, 'docs/0.9/index.html'), 'index');
    writeFileSync(path.join(build, 'docs/page.html'), 'page');
    assert.equal(builtFile(build, '/docs/page'), path.join(build, 'docs/page.html'));
    assert.equal(builtFile(build, '/docs/0.9'), path.join(build, 'docs/0.9.html'));
    assert.equal(builtFile(build, '/docs/0.9/'), path.join(build, 'docs/0.9/index.html'));
    assert.equal(builtFile(build, '/docs/none'), null);
    assert.equal(builtFile(path.join(build, 'docs/0.9'), '/%2e%2e/page'), null);
  } finally {
    rmSync(build, {recursive: true, force: true});
  }
});

test('the check of the built pages names every kind of problem', () => {
  const base = 'https://images.example/docs-1/';
  const image = {name: 'a/one', src: `${base}img/docs/a/one.ar.dark.webp`, visible: true, naturalWidth: 20, width: 10, height: 5};
  const page = change => ({images: [{...image, ...change}], failed: [], theme: 'dark', dir: 'rtl'});
  const status = new Map([[image.src, 200], ['https://other.example/x.webp', 200], ['/img/docs/a.webp', 200]]);
  const arabic = {locale: 'ar', theme: 'dark'};
  const problems = (subject, at = arabic, answers = status) => problemsOf(subject, at, base, answers).join('\n');
  assert.equal(problems(page({})), '');
  assert.equal(problems({...page({}), images: [image, {...image, visible: false, naturalWidth: 0, width: 0, height: 0}]}), '', 'the hidden theme is not loaded by the browser');
  assert.match(problems(page({src: 'https://other.example/x.webp'})), /is not below/);
  assert.match(problems(page({src: '/img/docs/a.webp'})), /is not below/);
  assert.match(problems(page({}), arabic, new Map([[image.src, 404]])), /answers 404/);
  assert.match(problems(page({naturalWidth: 0})), /no natural width/);
  assert.match(problems({...page({}), images: []}), /no screenshot is visible/);
  assert.match(problems({...page({}), failed: ['a/one']}), /fallback text/);
  assert.match(problems({...page({}), theme: 'light'}), /theme is light/);
  assert.match(problems({...page({}), dir: 'ltr'}), /direction is ltr/);
});

test('the scan for private data finds terms, home folders, addresses, keys and metadata, and names no term', () => {
  const terms = readTerms('# private\nSecret Garden\nzed\n', [{label: 'the user name of this PC', text: 'husam'}]);
  const found = text => findingsIn(text, terms);
  assert.deepEqual(found('Projects\nsecret garden\n12 files'), ['term in line 2']);
  assert.deepEqual(found('SecretGarden.Web'), ['term in line 2'], 'written together');
  assert.deepEqual(found('zed'), ['term in line 3']);
  assert.deepEqual(found('organized'), [], 'a short term only as a word');
  assert.deepEqual(found('Copyright 2026 Husam Ebish'), [], 'the licensor is public');
  assert.deepEqual(found('D:\\work\\husam\\x'), ['the user name of this PC']);
  assert.deepEqual(found('C:\\Users\\somebody\\source'), ['a home folder']);
  assert.deepEqual(found('/home/somebody/x and /home/contextindex/x'), ['a home folder']);
  assert.deepEqual(found('/home/contextindex/data'), []);
  assert.deepEqual(found('admin@example.com, admin@exampte.org, a@b.example, me@host.invalid'), []);
  assert.deepEqual(found('me@real-company.ch'), ['an e-mail address']);
  assert.deepEqual(found('ghp_' + '0123456789abcdef'), ['a key or token']);

  const part = (name, data) => Buffer.concat([Buffer.from(name), Buffer.from(new Uint32Array([data.length]).buffer), data, Buffer.alloc(data.length % 2)]);
  const webp = (...parts) => { const body = Buffer.concat([Buffer.from('WEBP'), ...parts]); return Buffer.concat([Buffer.from('RIFF'), Buffer.from(new Uint32Array([body.length]).buffer), body]); };
  assert.deepEqual(webpProblems(webp(part('VP8 ', Buffer.alloc(11)))), []);
  assert.deepEqual(webpProblems(webp(part('VP8X', Buffer.alloc(10)), part('VP8 ', Buffer.alloc(8)), part('EXIF', Buffer.from('path')))), ['holds "EXIF" data beside the picture']);
  assert.deepEqual(webpProblems(Buffer.concat([webp(part('VP8 ', Buffer.alloc(8))), Buffer.from('more')])), ['data after the end of the picture']);
  assert.deepEqual(webpProblems(Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"/>')), ['not a WebP file']);
});

test('release-images makes one commit and one tag with exactly the images the pages show, and never replaces a tag', () => {
  const source = makeCheckout(parts => { parts.images['img/docs/old/gone.en.light.webp'] = Buffer.from('old'); });
  const repo = path.join(source, 'clone');
  const template = path.join(source, 'template');
  const git = (...args) => {
    const result = spawnSync('git', args, {cwd: repo, encoding: 'utf8'});
    assert.equal(result.status, 0, result.stderr);
    return result.stdout.trim();
  };
  const run = options => release({source, images: path.join(source, 'images'), repo, tag: 'docs-1', log: () => {}, ...options});
  try {
    for (const dir of [repo, template]) mkdirSync(dir);
    for (const file of ['README.md', 'LICENSE.md', '.gitattributes']) writeFileSync(path.join(template, file), `${file}\n`);
    git('init', '-q', '-b', 'main');
    for (const [key, value] of [['user.name', 'Docs test'], ['user.email', 'docs@example.invalid'], ['commit.gpgsign', 'false'], ['core.hooksPath', '.none']]) git('config', key, value);

    assert.throws(() => run({}), /has no README\.md: use --template/);
    run({template});
    assert.deepEqual(git('ls-tree', '-r', '--name-only', 'docs-1').split('\n'),
      ['.gitattributes', 'LICENSE.md', 'README.md', 'img/docs/a/one.en.dark.webp', 'img/docs/a/one.en.light.webp']);
    assert.equal(git('rev-list', '--count', 'HEAD'), '1');
    assert.throws(() => run({}), /The tag docs-1 exists/);
    assert.throws(() => run({tag: 'docs-9'}), /No version of the documentation shows the tag docs-9/);

    const config = path.join(source, 'docs-site/docs-images.config.json');
    writeFileSync(config, readFileSync(config, 'utf8').replaceAll('docs-1', 'docs-2'));
    writeFileSync(path.join(repo, 'build.js'), 'code');
    assert.throws(() => run({tag: 'docs-2'}), /uncommitted changes/);
    git('add', '-A');
    git('commit', '-q', '-m', 'code');
    assert.throws(() => run({tag: 'docs-2'}), /only pictures and their license, found: build\.js/);

    writeFileSync(path.join(source, 'images/img/docs/a/one.en.dark.webp'), 'changed');
    assert.throws(() => run({tag: 'docs-2'}), /another image than the registry/);
  } finally {
    rmSync(source, {recursive: true, force: true});
  }
});
