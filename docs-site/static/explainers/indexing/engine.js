// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"use strict";
/* The real arithmetic of the ContextIndex indexing and search pipeline, ported line by line from the product code (C#) so that every number
   on the page is computed, never typed in. Each function names its source file. Paths are relative to the repository root, below src/. */
const Engine = (() => {
  const K = {
    chunkTarget: 1200, chunkMax: 2400,            // SystemSettings.ChunkTargetCharacters / ChunkMaxCharacters
    embedMaxChars: 4000,                          // EmbeddingText.MaxCharacters
    maxTokens: 512, dims: 384,                    // multilingual-e5-small (ModelCatalog.cs)
    bm25K1: 1.2, bm25B: 0.75,                     // KeywordCorpusResult.Bm25K1 / Bm25B (SQLite FTS5 bm25())
    rrfK: 60,                                     // SearchService.RrfK
    definingBoost: 0.5,                           // SearchService.BoostDefiningDocuments: 0.5 / (RrfK + 1)
    testPenaltyPercent: 10,                       // SystemSettings.SearchTestFilePenaltyPercent
    hnswThreshold: 5000                           // PostgresKnowledgeStore.DefaultApproximateSearchThreshold
  };

  /* ---- ContextIndex.Plugins.Sdk/Text/ChunkBuilder.cs ---- */
  const lineLen = (lines, s, e) => { let n = 0; for (let l = s; l <= e && l <= lines.length; l++) n += lines[l - 1].length + 1; return n; };
  const blank = (x) => x.trim() === "";
  function onlyBlankBetween(lines, prevEnd, nextStart) {
    for (let l = prevEnd + 1; l < nextStart; l++) if (l >= 1 && l <= lines.length && !blank(lines[l - 1])) return false;
    return nextStart > prevEnd;
  }
  function splitSegment(lines, seg, target, max) {
    const out = []; let start = seg.s, size = 0, lastBlank = -1;
    for (let line = seg.s; line <= seg.e; line++) {
      const len = lines[line - 1].length + 1;
      if (size + len > max && line > start) {
        const cut = lastBlank > start && !seg.atomic ? lastBlank : line - 1;
        out.push({ ...seg, s: start, e: cut, newChunk: start === seg.s && seg.newChunk });
        start = cut + 1; size = lineLen(lines, start, line); lastBlank = -1; continue;
      }
      size += len;
      if (blank(lines[line - 1]) && size >= target / 2) lastBlank = line;
    }
    if (start <= seg.e) out.push({ ...seg, s: start, e: seg.e, newChunk: start === seg.s && seg.newChunk });
    return out;
  }
  /* segments: [{s,e,path,atomic,newChunk}] (1-based inclusive lines). Returns chunks with the reason each one ended. */
  function buildChunks(lines, segments, target = K.chunkTarget, max = K.chunkMax) {
    target = Math.max(200, target); max = Math.max(target, max);
    const pieces = [];
    for (const seg of [...segments].sort((a, b) => a.s - b.s)) {
      const s = Math.min(Math.max(seg.s, 1), Math.max(1, lines.length));
      const e = Math.min(Math.max(seg.e, s), Math.max(1, lines.length));
      const n = { ...seg, s, e };
      if (lineLen(lines, s, e) <= max) pieces.push({ ...n, split: false });
      else for (const p of splitSegment(lines, n, target, max)) pieces.push({ ...p, split: true });
    }
    const chunks = []; let cur = null; let why = "";
    const emit = (c, reason) => {
      let s = c.s, e = c.e;
      while (s < e && blank(lines[s - 1])) s++;
      while (e > s && blank(lines[e - 1])) e--;
      chunks.push({ s, e, path: c.path, chars: lineLen(lines, s, e), reason });
    };
    for (const p of pieces) {
      if (!cur) { cur = p; continue; }
      const merged = lineLen(lines, cur.s, p.e);
      if (!p.newChunk && onlyBlankBetween(lines, cur.e, p.s) && merged <= target) { cur = { ...cur, e: p.e }; continue; }
      emit(cur, p.newChunk ? "heading" : cur.split ? "split" : merged > target ? "target" : "gap"); cur = p;
    }
    if (cur) emit(cur, "end");
    return chunks;
  }

  /* ---- ContextIndex.Core/Text/EmbeddingText.cs ---- */
  function composeEmbeddingText(title, headingPath, chunkText) {
    let s = title.trim();
    if (headingPath && headingPath.trim() && headingPath.trim() !== title.trim()) s += " > " + headingPath.trim();
    s += "\n" + chunkText;
    return s.length > K.embedMaxChars ? s.slice(0, K.embedMaxChars) : s;
  }
  const estimateTokens = (text) => Math.max(1, Math.floor(text.length / 4));

  /* SHA-256 (EmbeddingText.Sha256Hex hashes the UTF-8 bytes; the page hashes UTF-8 too, synchronously, without a library). */
  function sha256Hex(str) {
    const bytes = new TextEncoder().encode(str);
    const R = (x, n) => (x >>> n) | (x << (32 - n));
    const k = new Uint32Array(64); let p = 2;
    for (let i = 0; i < 64; p++) { let ok = true; for (let d = 2; d * d <= p; d++) if (p % d === 0) { ok = false; break; } if (ok) k[i++] = (Math.cbrt(p) % 1) * 4294967296; }
    const h = new Uint32Array(8); p = 2;
    for (let i = 0; i < 8; p++) { let ok = true; for (let d = 2; d * d <= p; d++) if (p % d === 0) { ok = false; break; } if (ok) h[i++] = (Math.sqrt(p) % 1) * 4294967296; }
    const len = bytes.length, total = ((len + 9 + 63) >> 6) << 6, m = new Uint8Array(total);
    m.set(bytes); m[len] = 0x80;
    const dv = new DataView(m.buffer); dv.setUint32(total - 4, (len * 8) >>> 0); dv.setUint32(total - 8, Math.floor((len * 8) / 4294967296));
    const w = new Uint32Array(64);
    for (let o = 0; o < total; o += 64) {
      for (let i = 0; i < 16; i++) w[i] = dv.getUint32(o + i * 4);
      for (let i = 16; i < 64; i++) { const a = R(w[i - 15], 7) ^ R(w[i - 15], 18) ^ (w[i - 15] >>> 3), b = R(w[i - 2], 17) ^ R(w[i - 2], 19) ^ (w[i - 2] >>> 10); w[i] = (w[i - 16] + a + w[i - 7] + b) | 0; }
      let [a, b, c, d, e, f, g, hh] = h;
      for (let i = 0; i < 64; i++) {
        const t1 = (hh + (R(e, 6) ^ R(e, 11) ^ R(e, 25)) + ((e & f) ^ (~e & g)) + k[i] + w[i]) | 0;
        const t2 = ((R(a, 2) ^ R(a, 13) ^ R(a, 22)) + ((a & b) ^ (a & c) ^ (b & c))) | 0;
        hh = g; g = f; f = e; e = (d + t1) | 0; d = c; c = b; b = a; a = (t1 + t2) | 0;
      }
      h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
    }
    return [...h].map((x) => (x >>> 0).toString(16).padStart(8, "0")).join("");
  }

  /* ---- ContextIndex.Infrastructure/Embeddings/EmbeddingPooling.cs ---- hidden: array of T token states (each an array of D numbers) */
  function pool(mode, hidden) {
    const T = hidden.length, D = hidden[0].length, v = new Array(D).fill(0);
    if (mode === "cls") return hidden[0].slice();
    if (mode === "last") return hidden[T - 1].slice();
    for (const h of hidden) for (let d = 0; d < D; d++) v[d] += h[d];
    return v.map((x) => x / T);
  }
  const norm = (v) => Math.sqrt(v.reduce((s, x) => s + x * x, 0));
  const finish = (v) => { const n = norm(v); return n > 0 ? v.map((x) => x / n) : v; };
  const dot = (a, b) => a.reduce((s, x, i) => s + x * b[i], 0);
  const cosine = (a, b) => dot(a, b) / (norm(a) * norm(b));

  /* ---- ContextIndex.Plugins.Sdk/Text/LineIndex.cs  TextUtilities.SplitIdentifier ---- */
  function splitIdentifier(id) {
    let sb = "";
    const up = (c) => c !== c.toLowerCase() && c === c.toUpperCase(), low = (c) => c !== c.toUpperCase() && c === c.toLowerCase();
    for (let i = 0; i < id.length; i++) {
      const c = id[i];
      if (c === "_" || c === "-" || c === ".") { sb += " "; continue; }
      if (i > 0 && up(c) && (low(id[i - 1]) || (i + 1 < id.length && low(id[i + 1]) && up(id[i - 1])))) sb += " ";
      sb += c.toLowerCase();
    }
    return sb.trim();
  }
  /* ---- ContextIndex.Infrastructure/Persistence/KnowledgeRows.cs  QueryTerms: the words of the query plus split identifiers ---- */
  function queryTerms(query) {
    const terms = [];
    for (const [raw] of query.matchAll(/[\p{L}\p{N}_]+/gu)) {
      if (raw.length >= 2) terms.push(raw.toLowerCase());
      for (const part of splitIdentifier(raw).split(" ")) if (part.length >= 2) terms.push(part);
    }
    return [...new Set(terms)].slice(0, 24);
  }
  /* SqliteKnowledgeStore.Phrase / PostgresFullText.BuildQueryTerms: a term of four or more characters also matches as a prefix */
  const termMatches = (term, token) => (term.length >= 4 ? token.startsWith(term) : token === term);

  /* ---- DocumentBuilder.BuildSearchText + FTS5 tokenizer unicode61 remove_diacritics 2 (lower-case alphanumeric runs) ---- */
  function searchText(title, headingPath, text, path) {
    let s = title + "\n";
    if (headingPath) s += headingPath + "\n";
    if (path) s += path.replace(/[\/_-]/g, " ") + "\n";
    s += text;
    const extra = new Set();
    for (const m of text.matchAll(/[A-Za-z_][A-Za-z0-9_]{2,}/g)) {
      const v = m[0]; let inner = false;
      for (let i = 1; i < v.length; i++) if (v[i] === "_" || (v[i] !== v[i].toLowerCase() && v[i - 1] === v[i - 1].toLowerCase())) inner = true;
      if (!inner) continue;
      const sp = splitIdentifier(v);
      if (sp.includes(" ") && extra.size < 2000) extra.add(sp);
    }
    if (extra.size) s += "\n" + [...extra].join(" ");
    return s;
  }
  const ftsTokens = (s) => (s.toLowerCase().normalize("NFD").replace(/[̀-ͯ]/g, "").match(/[\p{L}\p{N}]+/gu) || []);

  /* ---- ContextIndex.Core/Storage/KnowledgeModels.cs ---- */
  const bm25Idf = (N, n) => { const v = Math.log((N - n + 0.5) / (n + 0.5)); return v <= 0 ? 1e-6 : v; };
  const bm25Tf = (f, len, avg) => (f * (K.bm25K1 + 1)) / (f + K.bm25K1 * (1 - K.bm25B + (K.bm25B * len) / avg));
  /* docs: array of token arrays; query: array of terms. Returns per doc {score, parts:[{term,f,tf,idf,part}]}, plus corpus statistics. */
  function bm25(docs, query) {
    const N = docs.length, avg = docs.reduce((s, d) => s + d.length, 0) / N;
    const stats = query.map((t) => { const n = docs.filter((d) => d.some((x) => termMatches(t, x))).length; return { term: t, n, idf: bm25Idf(N, n) }; });
    const rows = docs.map((d, i) => {
      const parts = stats.map((s) => { const f = d.filter((x) => termMatches(s.term, x)).length; const tf = f ? bm25Tf(f, d.length, avg) : 0; return { term: s.term, f, tf, idf: s.idf, part: tf * s.idf }; });
      return { i, len: d.length, parts, score: parts.reduce((a, p) => a + p.part, 0) };
    });
    return { N, avg, stats, rows };
  }

  /* ---- ContextIndex.Modules.Knowledge/Search/SearchService.cs ---- */
  const rrfTerm = (rank1) => 1 / (K.rrfK + rank1);      // the code's rank is 0-based: 1.0 / (RrfK + rank + 1)
  function fuse(lists) {
    const m = new Map();
    for (const list of lists) list.forEach((id, i) => { m.set(id, (m.get(id) || 0) + rrfTerm(i + 1)); });
    return m;
  }
  const definingBoost = () => K.definingBoost / (K.rrfK + 1);
  const testFactor = () => 1 - Math.min(Math.max(K.testPenaltyPercent, 0), 50) / 100;

  /* ---- ContextIndex.Core/Storage/EntityNameRanking.cs ---- */
  const DEFINITION_KINDS = ["application", "feature", "service", "module", "endpoint", "class", "interface", "struct", "record", "enum", "mixin", "extension", "widget", "package", "library", "database", "schema", "table", "view", "procedure", "sql_function", "trigger", "sequence"];
  const PROSE_KINDS = ["document", "section", "diagram", "diagram_node"];
  const kindTier = (k) => (DEFINITION_KINDS.includes(k) ? 0 : PROSE_KINDS.includes(k) ? 2 : 1);
  const matchTier = (name, term) => { const a = name.toLowerCase(), b = term.toLowerCase(); return a === b ? 0 : a.startsWith(b) ? 1 : a.includes(b) ? 2 : 3; };
  /* ORDER BY tier, kt, len, certainty, id */
  function rankEntities(entities, term) {
    return entities.map((e) => ({ ...e, tier: matchTier(e.name, term), kt: kindTier(e.kind), len: e.name.length }))
      .sort((a, b) => a.tier - b.tier || a.kt - b.kt || a.len - b.len || a.certainty - b.certainty);
  }

  /* ---- deterministic pseudo-random numbers for the illustrative vectors ---- */
  function rng(seed) { let s = seed >>> 0; return () => { s = (s + 0x6d2b79f5) >>> 0; let t = s; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }

  return { K, buildChunks, lineLen, composeEmbeddingText, estimateTokens, sha256Hex, pool, finish, norm, dot, cosine, splitIdentifier, queryTerms, termMatches, searchText, ftsTokens, bm25Idf, bm25Tf, bm25, rrfTerm, fuse, definingBoost, testFactor, kindTier, matchTier, rankEntities, rng };
})();
if (typeof module !== "undefined") module.exports = Engine;
