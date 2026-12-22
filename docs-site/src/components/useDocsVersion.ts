// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
import {useActiveVersion} from '@docusaurus/plugin-content-docs/client';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import {docsRoute, versionedPath} from './docsVersion';

/** The name of the version of the documentation that is being read ("current" for Next); undefined outside the documentation. */
export function useDocsVersionName(): string | undefined {
  return useActiveVersion(undefined)?.name;
}

/** The route of the version being read relative to the base URL ("/docs" outside the documentation: the latest release). */
export function useDocsRoute(): string {
  const {siteConfig} = useDocusaurusContext();
  return docsRoute(useActiveVersion(undefined)?.path, siteConfig.baseUrl);
}

/** A link to a page below /docs that stays in the version being read. */
export function useVersionedPath(to: string | undefined): string | undefined {
  const route = useDocsRoute();
  return to === undefined ? undefined : versionedPath(to, route);
}
