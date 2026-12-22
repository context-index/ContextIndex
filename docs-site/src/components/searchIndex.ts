// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1

/*
 * Reads the search index in the search plugin's worker. The build stores the index compressed (scripts/compress-search-index.mjs), and
 * scripts/search-index-loader.cjs puts this function in the place of the plugin's own fetch. Tested by tests/search-index.test.mjs.
 */

/** "/docs/next/search-index.json?_=abc" → "/docs/next/search-index.json.gz?_=abc". */
export const compressedUrl = (url: string): string => url.replace(/\.json(?=\?|$)/, '.json.gz');

/** The parsed index. The plain file is the fallback for a build without the compression step (`docusaurus build` on its own). */
export async function fetchSearchIndex(url: string): Promise<unknown> {
  let response = await fetch(compressedUrl(url));
  if (!response.ok) response = await fetch(url);
  if (!response.ok) throw new Error(`The search index is not available (HTTP ${response.status}).`);
  const data = await response.arrayBuffer();
  // Some web servers send a .gz file with "Content-Encoding: gzip": the browser has then decompressed it already.
  const [first, second] = new Uint8Array(data);
  if (first !== 0x1f || second !== 0x8b) return JSON.parse(new TextDecoder().decode(data));
  return new Response(new Blob([data]).stream().pipeThrough(new DecompressionStream('gzip'))).json();
}
