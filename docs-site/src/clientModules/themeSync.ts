// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// The theme choice shared with the other contextindex.ch sites, in the browser (src/components/themeChoice.ts explains the three ways).
// The theme menu of the top bar (src/theme/Navbar) keeps the reader's choice with keepThemeChoice; this client module adds the choice
// to the links to the other sites: all links after each page change and after a new choice, and a link again just before it is
// followed, opened in a new tab or copied (also links rendered later, such as those of the menu on narrow screens).
import ExecutionEnvironment from '@docusaurus/ExecutionEnvironment';
import siteConfig from '@generated/docusaurus.config';
import siteStorage from '@generated/site-storage';
import {
  isSharedHost,
  isThemeChoice,
  readThemeCookie,
  storeThemeChoice,
  storedThemeChoice,
  themeCookie,
  withThemeParam,
  type ThemeChoice,
} from '@site/src/components/themeChoice';

/** Docusaurus' storage key of the color mode (theme-common colorMode.tsx; the inline script of theme-classic). */
export const docusaurusThemeKey = `theme${siteStorage.namespace}`;

/** The configured origins of the website and the performance site (a staging build points at other hosts than contextindex.ch). */
const siblingOrigins = [siteConfig.customFields?.websiteOrigin, siteConfig.customFields?.performanceOrigin].flatMap(origin => {
  try {
    return typeof origin === 'string' ? [new URL(origin).origin] : [];
  } catch {
    return [];
  }
});

/** The choice of this tab when the browser keeps none (storage blocked). */
let tabChoice: ThemeChoice | null = null;

function storage(): Storage | null {
  try {
    return window[siteStorage.type] ?? null;
  } catch {
    return null;
  }
}

/** Whether this page runs on contextindex.ch or a subdomain, where the shared cookie holds the choice. */
export function onSharedHost(): boolean {
  return isSharedHost(window.location.hostname);
}

/** The shared cookie (only on a contextindex.ch host), or null. */
export function sharedThemeCookie(): ThemeChoice | null {
  if (!onSharedHost()) return null;
  try {
    return readThemeCookie(document.cookie);
  } catch {
    return null;
  }
}

/** The reader's choice: the shared cookie on a contextindex.ch host, else what the documentation keeps; null when the reader never chose. */
export function currentThemeChoice(): ThemeChoice | null {
  const shared = sharedThemeCookie();
  if (shared) return shared;
  const kept = storage();
  try {
    const stored = kept ? storedThemeChoice(kept, docusaurusThemeKey) : null;
    if (stored) return stored;
  } catch {
    // Storage blocked: the choice of this tab.
  }
  return tabChoice;
}

/** The choice that arrived with ?ci-theme but could not be stored (the inline script of the head; themeChoice.ts). */
export function themeChoiceFromLink(): ThemeChoice | null {
  const value = (window as {ciThemeFromLink?: unknown}).ciThemeFromLink;
  return isThemeChoice(value) ? value : null;
}

/**
 * Keeps the reader's choice: the documentation's storage (Docusaurus' setColorMode applies it), and the shared cookie on a
 * contextindex.ch host. Then the links to the other sites carry it.
 */
export function keepThemeChoice(choice: ThemeChoice): void {
  tabChoice = choice;
  const kept = storage();
  try {
    if (kept) storeThemeChoice(kept, docusaurusThemeKey, choice);
  } catch {
    // Storage blocked: the choice stays in this tab.
  }
  if (onSharedHost()) {
    try {
      document.cookie = themeCookie(choice, window.location.protocol === 'https:');
    } catch {
      // Cookies blocked: the choice stays in this tab.
    }
  }
  decorateThemeLinks();
}

function decorate(anchor: Element, choice: ThemeChoice | null): void {
  const href = anchor.getAttribute('href');
  if (!href || href.startsWith('#')) return;
  const next = withThemeParam(href, choice, window.location.href, siblingOrigins);
  if (next !== href) anchor.setAttribute('href', next);
}

/** Adds the current choice to every link to the other contextindex.ch sites on the page. */
export function decorateThemeLinks(): void {
  const choice = currentThemeChoice();
  document.querySelectorAll('a[href]').forEach(anchor => decorate(anchor, choice));
}

if (ExecutionEnvironment.canUseDOM) {
  // A link is brought up to date again just before it is used: hovered (the status bar), focused, pressed, clicked with any button,
  // or opened in the context menu (open in a new tab, copy the address).
  const onUse = (event: Event) => {
    const anchor = event.target instanceof Element ? event.target.closest('a[href]') : null;
    if (anchor) decorate(anchor, currentThemeChoice());
  };
  for (const type of ['mouseover', 'focusin', 'pointerdown', 'click', 'auxclick', 'contextmenu']) {
    document.addEventListener(type, onUse, {capture: true, passive: true});
  }
  // Docusaurus sets html[data-theme-choice] on every change of the choice (the menu, another tab).
  if (typeof MutationObserver !== 'undefined') {
    new MutationObserver(() => decorateThemeLinks()).observe(document.documentElement, {attributes: true, attributeFilter: ['data-theme-choice']});
  }
}

/** Docusaurus client module lifecycle: the new page's links. */
export function onRouteDidUpdate(): void {
  decorateThemeLinks();
}
