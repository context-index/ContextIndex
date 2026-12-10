// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import {Redirect, useLocation} from '@docusaurus/router';
import useBaseUrl from '@docusaurus/useBaseUrl';

/**
 * "/docs" has no page of its own (every document lives below it): send the reader to the getting-started page, with the query and the
 * fragment. "/docs/" is the static redirect of docusaurus.config.ts (docsIndexPlugin) with the same target.
 */
export default function DocsRoot(): ReactNode {
  const {search, hash} = useLocation();
  return <Redirect to={{pathname: useBaseUrl('/docs/getting-started'), search, hash}} />;
}
