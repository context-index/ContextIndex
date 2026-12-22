// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
'use strict';
/*
 * Webpack loader for the worker of @easyops-cn/docusaurus-search-local: it reads the search index with src/components/searchIndex.ts,
 * because the build stores the index compressed (compress-search-index.mjs). The plugin has no option for this. A plugin update that
 * changes the line below fails the build here instead of breaking the search.
 */
const PLUGIN_READ = 'await (await fetch(url)).json()';

module.exports = function searchIndexLoader(source) {
  if (source.split(PLUGIN_READ).length !== 2) {
    throw new Error(`The search plugin's worker no longer contains "${PLUGIN_READ}" exactly once: adapt scripts/search-index-loader.cjs.`);
  }
  return `import {fetchSearchIndex} from '@site/src/components/searchIndex';\n${source.replace(PLUGIN_READ, 'await fetchSearchIndex(url)')}`;
};
