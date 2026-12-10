// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// The theme choice the documentation shares with the other contextindex.ch sites (plain TypeScript without React or Docusaurus, so
// `node --test` runs it: tests/theme-choice.test.mjs).
//
// The website, the performance report and the account pages keep the choice (light, dark or system) in the preference cookie ci-theme
// with Domain=contextindex.ch (contextindex-website wwwroot/js/theme-init.js, ops performance/db/assets/js/theme.js, cloud
// src/web/theme.ts). The documentation follows it in three ways:
// - on a contextindex.ch host (contextindex.ch or a subdomain such as docs.contextindex.ch) it reads and writes that cookie exactly
//   like theme-init.js, so the choice is shared automatically;
// - opened with ?ci-theme=light|dark|system (the other sites add it to their links here), it applies and keeps that choice and drops
//   the parameter from the address before the first paint (themeInlineScript);
// - its own links to those sites carry ?ci-theme=<choice> while the reader has made a choice (withThemeParam), so the choice also
//   travels from a host that cannot read the cookie (a mirror, the former GitHub Pages address). Without a choice of the reader the links carry nothing
//   and the other site keeps its own.
// Docusaurus applies the theme: its storage key "theme" holds light or dark (no key: follow the system), html[data-theme] is the applied
// theme and html[data-theme-choice] the choice. The documentation's own key ci-theme remembers that the reader chose, also "system".

export type ThemeChoice = 'light' | 'dark' | 'system';

/** The name of the shared cookie, of the URL parameter and of the documentation's own storage key. */
export const THEME_PARAM = 'ci-theme';

export function isThemeChoice(value: unknown): value is ThemeChoice {
  return value === 'light' || value === 'dark' || value === 'system';
}

/** contextindex.ch and its subdomains share the ci-theme cookie (Domain=contextindex.ch). */
export function isSharedHost(hostname: string): boolean {
  const host = hostname.toLowerCase();
  return host === 'contextindex.ch' || host.endsWith('.contextindex.ch');
}

/** The cookie as theme-init.js writes it: one year, the whole domain, SameSite=Lax, Secure on https. */
export function themeCookie(choice: ThemeChoice, https: boolean): string {
  return `${THEME_PARAM}=${choice}; Domain=contextindex.ch; Path=/; Max-Age=31536000; SameSite=Lax${https ? '; Secure' : ''}`;
}

/** The ci-theme value of a cookie header (document.cookie), or null. */
export function readThemeCookie(cookies: string): ThemeChoice | null {
  const match = /(?:^|;\s*)ci-theme=([^;]*)/.exec(cookies);
  return match && isThemeChoice(match[1]) ? match[1] : null;
}

type Storage = {getItem(key: string): string | null; setItem(key: string, value: string): void; removeItem(key: string): void};

/** The reader's choice kept by the documentation: its own key, else the light or dark Docusaurus kept before the shared menu. */
export function storedThemeChoice(storage: Storage, docusaurusKey: string): ThemeChoice | null {
  const own = storage.getItem(THEME_PARAM);
  if (isThemeChoice(own)) return own;
  const earlier = storage.getItem(docusaurusKey);
  return earlier === 'light' || earlier === 'dark' ? earlier : null;
}

/** Keeps a choice for the documentation: its own key, and Docusaurus' key (light or dark; none for the system). */
export function storeThemeChoice(storage: Storage, docusaurusKey: string, choice: ThemeChoice): void {
  storage.setItem(THEME_PARAM, choice);
  if (choice === 'system') storage.removeItem(docusaurusKey);
  else storage.setItem(docusaurusKey, choice);
}

/** The sites the choice travels to: contextindex.ch and its subdomains, and the configured origins (a staging build's hosts). */
export function isSiblingSite(url: URL, extraOrigins: readonly string[] = []): boolean {
  if (url.protocol !== 'https:' && url.protocol !== 'http:') return false;
  return isSharedHost(url.hostname) || extraOrigins.includes(url.origin);
}

/** A query string (without "?") with every `name` parameter removed and, when `value` is given, `name=value` appended. */
export function setQueryParam(query: string, name: string, value: string | null): string {
  const parts = query.split('&').filter(part => {
    if (!part) return false;
    const key = part.split('=', 1)[0];
    try {
      return decodeURIComponent(key.replace(/\+/g, ' ')) !== name;
    } catch {
      return true;
    }
  });
  if (value !== null) parts.push(`${encodeURIComponent(name)}=${encodeURIComponent(value)}`);
  return parts.join('&');
}

/**
 * The link `href` with ?ci-theme=<choice> when it leads to one of the other contextindex.ch sites (not to this site itself); without a
 * choice, the parameter is removed. Other links, relative ones and those of another scheme are returned unchanged. Other parameters and
 * the fragment keep their text.
 */
export function withThemeParam(href: string, choice: ThemeChoice | null, pageUrl: string, extraOrigins: readonly string[] = []): string {
  let url: URL;
  let page: URL;
  try {
    url = new URL(href, pageUrl);
    page = new URL(pageUrl);
  } catch {
    return href;
  }
  if (url.origin === page.origin || !isSiblingSite(url, extraOrigins)) return href;
  const hashAt = href.indexOf('#');
  const hash = hashAt < 0 ? '' : href.slice(hashAt);
  const beforeHash = hashAt < 0 ? href : href.slice(0, hashAt);
  const queryAt = beforeHash.indexOf('?');
  const base = queryAt < 0 ? beforeHash : beforeHash.slice(0, queryAt);
  const query = setQueryParam(queryAt < 0 ? '' : beforeHash.slice(queryAt + 1), THEME_PARAM, choice);
  const next = `${base}${query ? `?${query}` : ''}${hash}`;
  return next;
}

/**
 * The script that runs in <head>, before Docusaurus' own color mode script at the start of <body> (no flash of the wrong theme):
 * 1. ?ci-theme=light|dark|system: kept as the reader's choice (Docusaurus' storage, the documentation's key, and the shared cookie on a
 *    contextindex.ch host); the parameter leaves the address (history.replaceState; other parameters and the fragment stay).
 * 2. Otherwise, on a contextindex.ch host: the shared cookie wins over the documentation's storage; without a cookie, a choice the
 *    documentation kept is written to the cookie once (theme-init.js migrates its old storage value the same way).
 * 3. Otherwise Docusaurus applies the stored choice, or the system's theme.
 * Blocked cookies or storage never throw. A choice from the address that cannot be stored is left in window.ciThemeFromLink for the
 * theme menu, which then applies it to this tab.
 */
export function themeInlineScript(docusaurusKey: string, storageType: string): string {
  return `(function () {
  var key = ${JSON.stringify(docusaurusKey)};
  var param = ${JSON.stringify(THEME_PARAM)};
  function valid(value) { return value === 'light' || value === 'dark' || value === 'system'; }
  function storage() { try { return window[${JSON.stringify(storageType)}] || null; } catch (e) { return null; } }
  var host = location.hostname.toLowerCase();
  var shared = host === 'contextindex.ch' || host.slice(-16) === '.contextindex.ch';
  function cookie() {
    try {
      var match = /(?:^|;\\s*)ci-theme=([^;]*)/.exec(document.cookie);
      if (match && valid(match[1])) return match[1];
    } catch (e) {}
    return null;
  }
  function saveCookie(choice) {
    if (!shared) return;
    try {
      document.cookie = param + '=' + choice + '; Domain=contextindex.ch; Path=/; Max-Age=31536000; SameSite=Lax' + (location.protocol === 'https:' ? '; Secure' : '');
    } catch (e) {}
  }
  function store(choice) {
    try {
      var s = storage();
      s.setItem(param, choice);
      if (choice === 'system') s.removeItem(key); else s.setItem(key, choice);
      return s.getItem(param) === choice;
    } catch (e) { return false; }
  }
  function kept() {
    try {
      var s = storage();
      var own = s.getItem(param);
      if (valid(own)) return own;
      var earlier = s.getItem(key);
      if (earlier === 'light' || earlier === 'dark') return earlier;
    } catch (e) {}
    return null;
  }
  var choice = null;
  try {
    var parts = location.search.slice(1).split('&');
    var rest = [];
    var found = false;
    for (var i = 0; i < parts.length; i++) {
      var part = parts[i];
      if (!part) continue;
      var at = part.indexOf('=');
      var name = at < 0 ? part : part.slice(0, at);
      var isParam = false;
      try { isParam = decodeURIComponent(name.replace(/\\+/g, ' ')) === param; } catch (e) {}
      if (!isParam) { rest.push(part); continue; }
      found = true;
      var value = at < 0 ? '' : part.slice(at + 1);
      if (valid(value)) choice = value;
    }
    if (found) history.replaceState(history.state, '', location.pathname + (rest.length ? '?' + rest.join('&') : '') + location.hash);
  } catch (e) {}
  if (choice) {
    if (!store(choice)) window.ciThemeFromLink = choice;
    saveCookie(choice);
  } else if (shared) {
    var shown = cookie();
    if (shown) store(shown);
    else if (kept()) saveCookie(kept());
  }
})();`;
}
