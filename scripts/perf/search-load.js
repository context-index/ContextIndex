// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// k6 load test for concurrent search and MCP usage.
// Usage: k6 run -e BASE_URL=http://127.0.0.1:5184 -e API_KEY=cix_... -e PROJECT=legacy scripts/perf/search-load.js
import http from 'k6/http';
import { check } from 'k6';

const base = __ENV.BASE_URL || 'http://127.0.0.1:5184';
const key = __ENV.API_KEY;
const project = __ENV.PROJECT || '';
const queries = ['orders', 'customer orders trigger', 'Welche Tabelle speichert Bestellungen', 'inventory update', 'tabella ordini', 'CREATE TABLE'];

export const options = {
  scenarios: {
    users: { executor: 'constant-vus', vus: Number(__ENV.VUS || 20), duration: __ENV.DURATION || '30s' },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<1500'],
    // Per-endpoint latency (also makes k6 report each endpoint separately in the summary).
    'http_req_duration{name:search}': ['p(95)<1500'],
    'http_req_duration{name:impact}': ['p(95)<1500'],
    'http_req_duration{name:mcp}': ['p(95)<1500'],
  },
};

export default function () {
  const headers = { 'X-Api-Key': key };
  const q = queries[Math.floor(Math.random() * queries.length)];
  const mode = Math.random() < 0.5 ? 'hybrid' : 'keyword';
  const search = http.get(`${base}/api/v1/search?q=${encodeURIComponent(q)}&mode=${mode}${project ? `&project=${project}` : ''}`, { headers, tags: { name: 'search' } });
  check(search, { 'search 200': (r) => r.status === 200 });
  if (Math.random() < 0.3) {
    // 404 is an expected answer when the corpus has no such table (it must not count as a failed request).
    const impact = http.get(`${base}/api/v1/graph/impact?key=${encodeURIComponent('table:sales.orders')}`,
      { headers, tags: { name: 'impact' }, responseCallback: http.expectedStatuses(200, 404) });
    check(impact, { 'impact 200/404': (r) => r.status === 200 || r.status === 404 });
  }
  if (Math.random() < 0.2) {
    const mcp = http.post(`${base}/mcp`, JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name: 'search_knowledge', arguments: { query: q, pageSize: 5 } } }),
      { headers: { ...headers, 'Content-Type': 'application/json', Accept: 'application/json, text/event-stream' }, tags: { name: 'mcp' } });
    check(mcp, { 'mcp 200': (r) => r.status === 200 });
  }
}
