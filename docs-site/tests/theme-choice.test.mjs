// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// The theme choice shared with the other contextindex.ch sites (src/components/themeChoice.ts). Run: npm test in docs-site/
import {test} from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import vm from 'node:vm';
import {
  isSharedHost,
  readThemeCookie,
  setQueryParam,
  storeThemeChoice,
  storedThemeChoice,
  themeCookie,
  themeInlineScript,
  withThemeParam,
} from '../src/components/themeChoice.ts';

const docs = 'https://context-index.github.io/ContextIndex/de/docs/getting-started';

class MemoryStorage {
  constructor(entries = {}) {
    this.map = new Map(Object.entries(entries));
  }
  getItem(key) {
    return this.map.has(key) ? this.map.get(key) : null;
  }
  setItem(key, value) {
    this.map.set(key, String(value));
  }
  removeItem(key) {
    this.map.delete(key);
  }
}

test('links to the other contextindex.ch sites carry the choice; other parameters and the fragment stay', () => {
  assert.equal(withThemeParam('https://contextindex.ch/', 'dark', docs), 'https://contextindex.ch/?ci-theme=dark');
  assert.equal(withThemeParam('https://contextindex.ch/de/how-indexing-works', 'light', docs), 'https://contextindex.ch/de/how-indexing-works?ci-theme=light');
  assert.equal(withThemeParam('https://performance.contextindex.ch/en/', 'system', docs), 'https://performance.contextindex.ch/en/?ci-theme=system');
  assert.equal(withThemeParam('https://account.contextindex.ch/sign-in?next=%2Fkeys#top', 'dark', docs), 'https://account.contextindex.ch/sign-in?next=%2Fkeys&ci-theme=dark#top');
  // A new choice replaces the earlier one; without a choice the parameter goes.
  assert.equal(withThemeParam('https://contextindex.ch/?ci-theme=dark&a=1', 'light', docs), 'https://contextindex.ch/?a=1&ci-theme=light');
  assert.equal(withThemeParam('https://contextindex.ch/?a=1&ci-theme=dark#x', null, docs), 'https://contextindex.ch/?a=1#x');
});

test('links within the documentation, to other hosts and of other schemes stay as they are', () => {
  for (const href of ['/ContextIndex/docs/cli', '../user-guide', '#install', 'https://github.com/context-index/ContextIndex', 'mailto:info@contextindex.ch', 'https://contextindex.ch.example.org/', 'https://notcontextindex.ch/']) {
    assert.equal(withThemeParam(href, 'dark', docs), href, href);
  }
  // On docs.contextindex.ch its own links stay; the website still gets the choice (the cookie holds it too).
  assert.equal(withThemeParam('https://docs.contextindex.ch/docs/cli', 'dark', 'https://docs.contextindex.ch/docs/'), 'https://docs.contextindex.ch/docs/cli');
  assert.equal(withThemeParam('https://contextindex.ch/', 'dark', 'https://docs.contextindex.ch/docs/'), 'https://contextindex.ch/?ci-theme=dark');
});

test('a configured staging origin counts as one of the sites', () => {
  assert.equal(withThemeParam('https://staging.example.org/de/', 'dark', docs, ['https://staging.example.org']), 'https://staging.example.org/de/?ci-theme=dark');
  assert.equal(withThemeParam('https://staging.example.org/de/', 'dark', docs), 'https://staging.example.org/de/');
});

test('query helper removes every occurrence and keeps the others verbatim', () => {
  assert.equal(setQueryParam('a=1+2&ci-theme=x&b=%20&ci-theme', 'ci-theme', 'dark'), 'a=1+2&b=%20&ci-theme=dark');
  assert.equal(setQueryParam('', 'ci-theme', null), '');
});

test('the shared cookie: contextindex.ch and its subdomains, the format of theme-init.js', () => {
  assert.ok(isSharedHost('contextindex.ch'));
  assert.ok(isSharedHost('docs.contextindex.ch'));
  assert.ok(!isSharedHost('context-index.github.io'));
  assert.ok(!isSharedHost('evilcontextindex.ch'));
  assert.equal(themeCookie('dark', true), 'ci-theme=dark; Domain=contextindex.ch; Path=/; Max-Age=31536000; SameSite=Lax; Secure');
  assert.equal(readThemeCookie('a=b; ci-theme=system; c=d'), 'system');
  assert.equal(readThemeCookie('ci-theme=blue'), null);
  assert.equal(readThemeCookie('xci-theme=dark'), null);
});

test('the documentation keeps the choice, also "system", next to Docusaurus\' light or dark', () => {
  const storage = new MemoryStorage({theme: 'dark'});
  assert.equal(storedThemeChoice(storage, 'theme'), 'dark', 'a choice of the earlier toggle');
  storeThemeChoice(storage, 'theme', 'system');
  assert.equal(storage.getItem('theme'), null);
  assert.equal(storedThemeChoice(storage, 'theme'), 'system');
  storeThemeChoice(storage, 'theme', 'light');
  assert.equal(storage.getItem('theme'), 'light');
  assert.equal(storedThemeChoice(new MemoryStorage(), 'theme'), null, 'no choice: the links carry nothing');
});

/** Runs the inline script of the head on a page address with a storage and cookies; returns what it left behind. */
function runInline(address, {storage = new MemoryStorage(), cookie = ''} = {}) {
  const url = new URL(address);
  const location = {hostname: url.hostname, protocol: url.protocol, pathname: url.pathname, search: url.search, hash: url.hash};
  const written = [];
  const replaced = [];
  const document = {
    get cookie() {
      return cookie;
    },
    set cookie(value) {
      written.push(value);
    },
  };
  const window = {localStorage: storage};
  const history = {state: null, replaceState: (_state, _title, next) => replaced.push(next)};
  vm.runInNewContext(themeInlineScript('theme', 'localStorage'), {window, document, location, history});
  return {storage, written, replaced, fromLink: window.ciThemeFromLink};
}

test('?ci-theme is applied, kept and removed from the address before the first paint', () => {
  const {storage, written, replaced} = runInline('https://context-index.github.io/ContextIndex/docs/cli?x=1&ci-theme=light#top');
  assert.equal(storage.getItem('theme'), 'light');
  assert.equal(storage.getItem('ci-theme'), 'light');
  assert.deepEqual(replaced, ['/ContextIndex/docs/cli?x=1#top']);
  assert.deepEqual(written, [], 'no cookie outside contextindex.ch');

  const system = runInline('https://context-index.github.io/ContextIndex/?ci-theme=system', {storage: new MemoryStorage({theme: 'dark'})});
  assert.equal(system.storage.getItem('theme'), null, 'system: Docusaurus follows the operating system');
  assert.equal(system.storage.getItem('ci-theme'), 'system');
  assert.deepEqual(system.replaced, ['/ContextIndex/']);

  const invalid = runInline('https://context-index.github.io/ContextIndex/?ci-theme=blue', {storage: new MemoryStorage({theme: 'dark'})});
  assert.equal(invalid.storage.getItem('theme'), 'dark', 'an unknown value changes nothing');
  assert.deepEqual(invalid.replaced, ['/ContextIndex/'], 'but leaves the address');

  const none = runInline('https://context-index.github.io/ContextIndex/docs/cli?x=1');
  assert.deepEqual(none.replaced, [], 'no parameter: the address stays');
});

test('on a contextindex.ch host the shared cookie holds the choice', () => {
  const fromCookie = runInline('https://docs.contextindex.ch/docs/cli', {storage: new MemoryStorage({theme: 'light'}), cookie: 'ci-theme=dark'});
  assert.equal(fromCookie.storage.getItem('theme'), 'dark', 'the cookie wins over the documentation\'s storage');
  assert.deepEqual(fromCookie.written, []);

  const fromLink = runInline('https://docs.contextindex.ch/docs/cli?ci-theme=system', {cookie: 'ci-theme=dark'});
  assert.equal(fromLink.storage.getItem('ci-theme'), 'system', 'the parameter wins over the cookie');
  assert.deepEqual(fromLink.written, ['ci-theme=system; Domain=contextindex.ch; Path=/; Max-Age=31536000; SameSite=Lax; Secure']);

  const migrated = runInline('https://docs.contextindex.ch/', {storage: new MemoryStorage({theme: 'light'})});
  assert.deepEqual(migrated.written, ['ci-theme=light; Domain=contextindex.ch; Path=/; Max-Age=31536000; SameSite=Lax; Secure'], 'a choice kept before goes to the cookie once');

  const nothing = runInline('https://docs.contextindex.ch/');
  assert.deepEqual(nothing.written, [], 'no choice anywhere: no cookie (the default is the system)');
});

test('blocked storage never throws; the choice from the address waits for the theme menu', () => {
  const blocked = {
    getItem() {
      throw new Error('blocked');
    },
    setItem() {
      throw new Error('blocked');
    },
    removeItem() {
      throw new Error('blocked');
    },
  };
  const {fromLink, replaced} = runInline('https://context-index.github.io/ContextIndex/?ci-theme=dark', {storage: blocked});
  assert.equal(fromLink, 'dark');
  assert.deepEqual(replaced, ['/ContextIndex/']);
});

test('the menu on narrow screens hides Docusaurus\' own theme toggle, which would bypass the shared choice', () => {
  // The rule keeps only the logo and the close button of the menu's header row (the toggle's classes are hashed CSS module names).
  const css = readFileSync(new URL('../src/css/custom.css', import.meta.url), 'utf8');
  assert.match(css, /\.ci-mobile-nav \.navbar-sidebar__brand > :not\(\.navbar__brand, \.navbar-sidebar__close\) \{\s*display: none;/);
  // The installed Docusaurus still renders that row as logo (navbar__brand), toggle and close button (navbar-sidebar__close).
  const theme = new URL('../node_modules/@docusaurus/theme-classic/lib/theme/Navbar/', import.meta.url);
  const header = readFileSync(new URL('MobileSidebar/Header/index.js', theme), 'utf8');
  assert.match(header, /className="navbar-sidebar__brand">\s*<NavbarLogo \/>\s*<NavbarColorModeToggle [^>]*\/>\s*<CloseButton \/>/);
  assert.match(header, /className="clean-btn navbar-sidebar__close"/);
  assert.match(readFileSync(new URL('Logo/index.js', theme), 'utf8'), /className="navbar__brand"/);
});
