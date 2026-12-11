// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// The addresses of the three sites that share one top bar (website, performance site, documentation) and the languages of the
// language menu. The website's own lists: Localization/SiteCulture.cs and UiLanguages.cs (contextindex-website); the performance
// site's: performance/worker/src/topbar.ts (ops repository). Change them together.

/** Same languages, order, native names and flags as the website, the performance site and the dashboard (UiLanguages.cs). */
export const uiLanguages: ReadonlyArray<{code: string; name: string; flag: string}> = [
  {code: 'en', name: 'English', flag: 'us'},
  {code: 'de', name: 'Deutsch', flag: 'ch'},
  {code: 'ar', name: 'العربية', flag: 'sy'},
  {code: 'tr', name: 'Türkçe', flag: 'tr'},
  {code: 'fr', name: 'Français', flag: 'fr'},
  {code: 'es', name: 'Español', flag: 'es'},
  {code: 'it', name: 'Italiano', flag: 'it'},
  {code: 'pt', name: 'Português', flag: 'pt'},
  {code: 'el', name: 'Ελληνικά', flag: 'gr'},
];

export const PRODUCTION_WEBSITE = 'https://contextindex.ch';
export const PRODUCTION_PERFORMANCE = 'https://performance.contextindex.ch';

/** A configured https origin without path, query or credentials (WEBSITE_ORIGIN, PERFORMANCE_ORIGIN), or the production host. */
export function siteOrigin(configured: unknown, production: string): string {
  try {
    const url = new URL(typeof configured === 'string' ? configured : '');
    if (url.protocol === 'https:' && url.pathname === '/' && !url.search && !url.hash && !url.username && !url.password) return url.origin;
  } catch {
    // Not a URL: production.
  }
  return production;
}

/** The website's pages in a language: "https://contextindex.ch/" and "https://contextindex.ch/de/how-indexing-works". */
export function websitePage(origin: string, locale: string, page = ''): string {
  return `${origin}/${locale === 'en' ? '' : `${locale}/`}${page}`;
}

/** The performance site in a language; every language has its prefix there, also English ("https://performance.contextindex.ch/en/"). */
export function performancePage(origin: string, locale: string): string {
  return `${origin}/${locale}/`;
}

/** The public repository (the website's SiteCulture.RepositoryUrl): the GitHub button of the top bar. */
export const REPOSITORY_URL = 'https://github.com/context-index/ContextIndex';

/** The website's page names (SiteCulture.cs). */
export const websitePages = {
  howIndexingWorks: 'how-indexing-works',
  indexingPipeline: 'indexing-pipeline',
  download: 'download',
  privacy: 'privacy',
  legal: 'legal',
} as const;
