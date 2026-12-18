// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1

/*
 * The versions of the documentation as the pages and the top bar see them (docs-site/README.md, "Versions"). Pure functions, tested by
 * tests/docs-version-links.test.mjs; the hooks that read the running site are in useDocsVersion.ts.
 */

/** The docs route of a version relative to the base URL: "/docs" (latest release), "/docs/0.9", "/docs/next". */
export function docsRoute(versionPath: string | undefined, baseUrl: string): string {
  if (!versionPath) return '/docs';
  const relative = versionPath.startsWith(baseUrl) ? versionPath.slice(baseUrl.length) : versionPath.replace(/^\/+/, '');
  return `/${relative}`.replace(/\/+$/, '');
}

/** A link to a page below /docs, kept inside the version that is being read ("/docs/cli" → "/docs/next/cli" in Next). */
export function versionedPath(to: string, route: string): string {
  return to.replace(/^\/docs(?=\/|$)/, route);
}
