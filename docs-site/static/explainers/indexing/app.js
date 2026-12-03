// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"use strict";
const $ = (id) => document.getElementById(id);

/* ---- MathML helpers: the formulas are typeset with MathML (offline, no library) ---- */
const M = {
  i: (x) => `<mi>${x}</mi>`, n: (x) => `<mn>${x}</mn>`, o: (x) => `<mo>${x}</mo>`, t: (x) => `<mtext>${x}</mtext>`,
  r: (...x) => `<mrow>${x.join("")}</mrow>`, sub: (a, b) => `<msub>${a}${b}</msub>`, sup: (a, b) => `<msup>${a}${b}</msup>`,
  f: (a, b) => `<mfrac>${a}${b}</mfrac>`, sum: (lo, hi) => `<munderover><mo>∑</mo>${lo}${hi}</munderover>`, sumu: (lo) => `<munder><mo>∑</mo>${lo}</munder>`,
  p: (...x) => `<mrow><mo>(</mo>${x.join("")}<mo>)</mo></mrow>`, nm: (x) => `<mrow><mo>‖</mo>${x}<mo>‖</mo></mrow>`, ab: (x) => `<mrow><mo>|</mo>${x}<mo>|</mo></mrow>`,
  math: (...x) => `<math display="block" class="m">${x.join("")}</math>`
};
const FORMULAS = [
  /* 1 */ [M.math(M.t("unchanged"), M.o("⇔"), M.sub(M.i("fp"), M.t("stored")), M.o("="), M.sub(M.i("fp"), M.t("now")), M.o("∧"), M.sub(M.i("token"), M.t("stored")), M.o("="), M.sub(M.i("token"), M.t("now"))), M.math(M.sub(M.i("hash"), M.t("content")), M.o("="), M.t("SHA-256"), M.p(M.i("text")))],
  /* 2 */ [M.math(M.t("analyze"), M.p(M.i("file")), M.o("→"), M.o("("), M.t("sections"), M.o(","), M.t("entities"), M.o(","), M.t("relations"), M.o(")"), M.o("·"), M.t("line"), M.o(","), M.t("certainty"))],
  /* 3 */ [M.math(M.t("size"), M.p(M.i("a"), M.o(".."), M.i("b")), M.o("="), M.sum(M.r(M.i("l"), M.o("="), M.i("a")), M.i("b")), M.p(M.ab(M.sub(M.i("line"), M.i("l"))), M.o("+"), M.n(1))), M.math(M.t("merge while size"), M.o("≤"), M.n("1200"), M.o("; "), M.t("split when size"), M.o(">"), M.n("2400"))],
  /* 4 */ [M.math(M.i("text"), M.o("="), M.i("title"), M.o("+"), M.t("&quot; &gt; &quot;"), M.o("+"), M.i("path"), M.o("+"), M.t("&quot;&#92;n&quot;"), M.o("+"), M.i("chunk")), M.math(M.i("h"), M.o("="), M.t("SHA-256"), M.p(M.i("text")), M.o(",   "), M.i("key"), M.o("="), M.p(M.i("model"), M.o(","), M.i("h"))), M.math(M.i("tokens"), M.o("≈"), M.t("max"), M.p(M.n(1), M.o(","), M.o("⌊"), M.f(M.ab(M.i("text")), M.n(4)), M.o("⌋")))],
  /* 5 */ [M.math(M.i("v"), M.o("="), M.f(M.n(1), M.i("T")), M.sum(M.r(M.i("t"), M.o("="), M.n(1)), M.i("T")), M.sub(M.i("h"), M.i("t"))), M.math(M.i("v̂"), M.o("="), M.f(M.i("v"), M.sub(M.nm(M.i("v")), M.n(2))))],
  /* 6 */ [M.math(M.t("search_text"), M.o("="), M.i("title"), M.o("+"), M.t("headings"), M.o("+"), M.t("file path (chunk 0)"), M.o("+"), M.i("text"), M.o("+"), M.t("split"), M.p(M.t("identifiers"))), M.math(M.t("bytes"), M.o("="), M.n(384), M.o("×"), M.n(4), M.o("="), M.n("1,536"))],
  /* 7 */ [M.math(M.t("resolve"), M.p(M.i("ref")), M.o("∈"), M.o("{"), M.t("exact, name, ambiguous, unresolved, external"), M.o("}")), M.math(M.t("mention"), M.p(M.i("n")), M.o("⇔"), M.ab(M.i("n")), M.o("≥"), M.n(4), M.o("∧"), M.i("n"), M.o("∉"), M.t("stopwords"), M.o("∧"), M.ab(M.t("candidates")), M.o("≤"), M.n(3), M.o("∧"), M.t("identifier-like"))],
  /* 8 */ [M.math(M.t("cos"), M.p(M.i("q"), M.o(","), M.i("d")), M.o("="), M.f(M.r(M.i("q"), M.o("·"), M.i("d")), M.r(M.nm(M.i("q")), M.nm(M.i("d")))), M.o("="), M.sumu(M.i("i")), M.sub(M.i("q"), M.i("i")), M.sub(M.i("d"), M.i("i")), M.o("   "), M.p(M.nm(M.i("q")), M.o("="), M.nm(M.i("d")), M.o("="), M.n(1))), M.math(M.t("%pgd%"), M.o("="), M.n(1), M.o("−"), M.t("cos"), M.p(M.i("q"), M.o(","), M.i("d")))],
  /* 9 */ [M.math(M.t("BM25"), M.p(M.i("d")), M.o("="), M.sumu(M.i("t")), M.t("idf"), M.p(M.i("t")), M.o("·"), M.f(M.r(M.i("f"), M.p(M.sub(M.i("k"), M.n(1)), M.o("+"), M.n(1))), M.r(M.i("f"), M.o("+"), M.sub(M.i("k"), M.n(1)), M.p(M.n(1), M.o("−"), M.i("b"), M.o("+"), M.i("b"), M.f(M.ab(M.i("d")), M.t("avgdl")))))), M.math(M.t("idf"), M.p(M.i("t")), M.o("="), M.t("ln"), M.p(M.f(M.r(M.i("N"), M.o("−"), M.i("n"), M.o("+"), M.n("0.5")), M.r(M.i("n"), M.o("+"), M.n("0.5")))), M.o("   "), M.sub(M.i("k"), M.n(1)), M.o("="), M.n("1.2"), M.o(","), M.i("b"), M.o("="), M.n("0.75"))],
  /* 10 */ [M.math(M.t("score"), M.p(M.i("d")), M.o("="), M.sumu(M.i("list")), M.f(M.n(1), M.r(M.i("k"), M.o("+"), M.sub(M.t("rank"), M.i("list")), M.p(M.i("d")))), M.o("   "), M.i("k"), M.o("="), M.n(60))],
  /* 11 */ [M.math(M.t("boost"), M.o("="), M.f(M.n("0.5"), M.r(M.i("k"), M.o("+"), M.n(1))), M.o("   "), M.t("score"), M.o("←"), M.t("score"), M.o("·"), M.p(M.n(1), M.o("−"), M.f(M.i("p"), M.n(100))), M.o(",   "), M.i("p"), M.o("="), M.n(10)), M.math(M.t("ORDER BY tier, kind tier, length, certainty"))]
];
const SOURCES = [
  ["src/ContextIndex.Modules.Indexing/Pipeline/IndexingPipeline.cs · ClassifyAsync, IsUnchanged, ParseFileAsync", "src/ContextIndex.Modules.Indexing/FileSelection/FileFilter.cs"],
  ["src/ContextIndex.Analyzers/CSharp/CSharpFileAnalyzer.cs · sections, chunks", "src/ContextIndex.Analyzers/CSharp/CSharpCorpusAnalyzer.cs · entities, relations", "src/ContextIndex.Analyzers/Markdown/MarkdownAnalyzer.cs", "src/ContextIndex.Modules.Indexing/Pipeline/DocumentBuilder.cs · Build"],
  ["src/ContextIndex.Plugins.Sdk/Text/ChunkBuilder.cs · Build, Split", "src/ContextIndex.Core/Settings/SystemSettings.cs · ChunkTargetCharacters 1200, ChunkMaxCharacters 2400", "src/ContextIndex.Analyzers/Markdown/MarkdownAnalyzer.cs · headings of level 1 and 2 start a chunk"],
  ["src/ContextIndex.Core/Text/EmbeddingText.cs · Compose, Hash, EstimateTokens", "src/ContextIndex.Infrastructure/Embeddings/UnigramTokenizer.cs", "src/ContextIndex.Infrastructure/Embeddings/ModelCatalog.cs · passage prefix, 512 tokens", "src/ContextIndex.Infrastructure/Embeddings/OnnxEmbeddingProvider.cs · EmbedAll"],
  ["src/ContextIndex.Infrastructure/Embeddings/EmbeddingPooling.cs · EmbeddingPoolingMath.Pool, Finish", "src/ContextIndex.Infrastructure/Embeddings/OnnxEmbeddingProvider.cs", "src/ContextIndex.Infrastructure/Embeddings/ModelCatalog.cs · multilingual-e5-small, 384 dimensions"],
  ["src/ContextIndex.Modules.Indexing/Pipeline/DocumentBuilder.cs · BuildSearchText", "src/ContextIndex.Infrastructure.Sqlite/SqliteKnowledgeSchema.cs · kn_chunks, kn_chunks_fts, kn_embeddings", "src/ContextIndex.Infrastructure.PostgreSql/PostgresKnowledgeStore.cs · tsvector, pgvector, DefaultApproximateSearchThreshold 5000", "src/ContextIndex.Modules.Indexing/Embedding/EmbeddingIndexer.cs"],
  ["src/ContextIndex.Modules.Indexing/Linking/KnowledgeLinker.cs · BuildMentionDictionary", "src/ContextIndex.Modules.Indexing/Linking/EntityResolver.cs · Resolve, Pick", "src/ContextIndex.Plugins.Sdk/Knowledge/Certainty.cs"],
  ["src/ContextIndex.Infrastructure.Sqlite/SqliteVectorIndex.cs", "src/ContextIndex.Infrastructure.PostgreSql/PostgresKnowledgeStore.cs · cosine search", "src/ContextIndex.Modules.Knowledge/Search/SearchService.cs · SemanticSearchAsync"],
  ["src/ContextIndex.Core/Storage/KnowledgeModels.cs · Bm25K1, Bm25B, Bm25Idf", "src/ContextIndex.Infrastructure/Persistence/KnowledgeRows.cs · QueryTerms", "src/ContextIndex.Infrastructure.Sqlite/SqliteKnowledgeStore.cs · bm25() of FTS5", "src/ContextIndex.Infrastructure.PostgreSql/PostgresKnowledgeStore.cs · KeywordSearchAsync"],
  ["src/ContextIndex.Modules.Knowledge/Search/SearchService.cs · Fuse, RrfK = 60"],
  ["src/ContextIndex.Modules.Knowledge/Search/SearchService.cs · BoostDefiningDocuments, ApplyTestFilePriorAsync, RerankAsync", "src/ContextIndex.Modules.Knowledge/Search/TestFiles.cs", "src/ContextIndex.Core/Storage/EntityNameRanking.cs", "src/ContextIndex.Core/Settings/SystemSettings.cs · SearchTestFilePenaltyPercent 10"]
];
const GROUPS = [{ key: "g_ingest", steps: [0, 1] }, { key: "g_index", steps: [2, 3, 4, 5, 6] }, { key: "g_search", steps: [7, 8, 9, 10] }];

/* ---- state ---- */
const state = { step: 0, t: 0, playing: false, speed: 1, lang: "en", theme: "dark" };
const reduced = matchMedia("(prefers-reduced-motion: reduce)");
const STEP_MS = 9500;
let update = null, last = 0, raf = 0;
const params = new URLSearchParams(location.hash.replace(/^#/, "") || location.search);
const L = (k) => (I18N[state.lang] && I18N[state.lang][k]) || I18N.en[k] || k;
const isolate = (node, str) => { node.textContent = ""; if (state.lang !== "ar") { node.textContent = str; return; } let last = 0; for (const m of str.matchAll(/[A-Za-z0-9](?:[A-Za-z0-9_.,\/:%+-]*[A-Za-z0-9_%])?/g)) { node.append(str.slice(last, m.index)); const b = document.createElement("bdi"); b.dir = "ltr"; b.textContent = m[0]; node.append(b); last = m.index + m[0].length; } node.append(str.slice(last)); };
const fill = (s, ...a) => s.replace(/\{(\d)\}/g, (_, i) => a[+i]);
const safe = { get(k) { try { return localStorage.getItem(k); } catch { return null; } }, set(k, v) { try { localStorage.setItem(k, v); } catch { /* ignore */ } } };

function applyLang(code) {
  const lang = LANGS.find((l) => l.code === code) || LANGS[0];
  state.lang = lang.code; document.documentElement.lang = lang.code; document.documentElement.dir = lang.dir;
  $("lang").value = lang.code; safe.set("ci-explainer-lang", lang.code);
  $("title").textContent = L("title"); $("subtitle").textContent = L("subtitle"); $("crumb").textContent = L("g_index") + " / " + L("title");
  $("skip").textContent = L("skip"); $("railTitle").textContent = L("steps"); $("langLabel").textContent = L("lang"); $("speedLabel").textContent = L("speed");
  $("prev").setAttribute("aria-label", L("prev")); $("prev").title = L("prev"); $("next").setAttribute("aria-label", L("next")); $("next").title = L("next");
  $("restart").setAttribute("aria-label", L("restart")); $("restart").title = L("restart"); $("scrub").setAttribute("aria-label", L("progress"));
  $("formulaHead").textContent = L("formula"); $("sourceHead").textContent = L("source"); $("sourceHint").textContent = L("source_hint");
  $("note").textContent = L("example"); $("swipe").textContent = L("swipe"); $("reduced").textContent = L("reduced"); $("sceneTitle").textContent = L("scene");
  $("streamTrack").dataset.ready = "1"; buildRail(); applyTheme(state.theme); renderStep(true);
}
function applyTheme(theme) {
  state.theme = theme; document.documentElement.dataset.theme = theme; document.documentElement.dataset.ciTheme = theme === "dark" ? "contextindex.dark-mode/dark" : "light";
  $("themeLabel").textContent = theme === "dark" ? L("theme_light") : L("theme_dark"); $("themeIcon").textContent = theme === "dark" ? "☀" : "☾"; safe.set("ci-explainer-theme", theme);
}
function buildRail() {
  const list = $("railList"); list.textContent = "";
  for (const g of GROUPS) {
    const gi = document.createElement("li"); gi.className = "grp"; gi.textContent = L(g.key); list.appendChild(gi);
    for (const s of g.steps) {
      const li = document.createElement("li"), b = document.createElement("button");
      b.dataset.step = s; b.dataset.uiId = "explainer.indexing.steps.step"; b.dataset.uiKey = String(s + 1);
      b.innerHTML = `<span class="num">${String(s + 1).padStart(2, "0")}</span><span class="lab"></span><i class="bar"><b></b></i>`; b.querySelector(".lab").textContent = L("t" + (s + 1));
      b.onclick = () => go(s, 0); li.appendChild(b); list.appendChild(li);
    }
  }
}
function renderStep(rebuild) {
  const s = state.step, root = $("sceneRoot");
  if (rebuild) { root.textContent = ""; update = Scenes[s](root, L); }
  $("kicker").textContent = fill(L("step_of"), s + 1, Scenes.length); $("stepTitle").textContent = L("t" + (s + 1)); isolate($("stepBody"), L("b" + (s + 1)));
  $("formula").innerHTML = FORMULAS[s].join("").replace("%pgd%", L("pgd")); $("sourceList").innerHTML = SOURCES[s].map((x) => { const [p, n] = x.split(" · "); return `<li><code>${p}</code>${n ? `<span>${n}</span>` : ""}</li>`; }).join("");
  document.querySelectorAll("#railList button").forEach((b) => { const on = +b.dataset.step === s; on ? b.setAttribute("aria-current", "step") : b.removeAttribute("aria-current"); });
  $("sceneTitle").textContent = L("scene") + ": " + L("t" + (s + 1));
  draw();
}
function draw() {
  const t = reduced.matches ? Math.max(state.t, 0) : state.t; if (update) update(t);
  $("scrub").value = Math.round(state.t * 1000); $("overall").style.width = ((state.step + state.t) / Scenes.length) * 100 + "%";
  document.querySelectorAll("#railList button").forEach((b) => { const i = +b.dataset.step; b.querySelector("b").style.width = (i < state.step ? 1 : i === state.step ? state.t : 0) * 100 + "%"; });
  const p = $("play"), last2 = state.step === Scenes.length - 1 && state.t >= 1;
  p.textContent = state.playing ? L("pause") : last2 ? L("replay") : L("play"); p.dataset.state = state.playing ? "pause" : "play";
  $("prev").disabled = state.step === 0; $("next").disabled = state.step === Scenes.length - 1;
}
function go(step, t = 0) {
  state.step = Math.min(Scenes.length - 1, Math.max(0, step)); state.t = reduced.matches ? 1 : t; renderStep(true);
  if (!state.playing) { /* stays paused */ } else { last = 0; }
}
function stop() { state.playing = false; cancelAnimationFrame(raf); draw(); }
function tick(now) {
  if (!state.playing) return;
  if (last) state.t += (Math.min(now - last, 120) * state.speed) / STEP_MS;
  last = now;
  if (state.t >= 1) {
    if (state.step < Scenes.length - 1) { go(state.step + 1, 0); } else { state.t = 1; draw(); stop(); return; }
  }
  draw(); raf = requestAnimationFrame(tick);
}
function play() {
  if (reduced.matches) return;
  if (state.playing) { stop(); return; }
  if (state.step === Scenes.length - 1 && state.t >= 1) go(0, 0);
  state.playing = true; last = 0; raf = requestAnimationFrame(tick); draw();
}
function init() {
  for (const l of LANGS) $("lang").add(new Option(l.name, l.code));
  const fromUrl = params.get("lang"), saved = safe.get("ci-explainer-lang"), nav = (navigator.language || "en").slice(0, 2);
  const lang = LANGS.some((l) => l.code === fromUrl) ? fromUrl : saved && LANGS.some((l) => l.code === saved) ? saved : LANGS.some((l) => l.code === nav) ? nav : "en";
  const th = params.get("theme") || safe.get("ci-explainer-theme") || (matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark");
  state.theme = th === "light" ? "light" : "dark";
  const stp = Math.min(Scenes.length, Math.max(1, parseInt(params.get("step") || "1", 10) || 1)) - 1; state.step = stp;
  state.t = params.has("t") ? Math.min(1, Math.max(0, parseFloat(params.get("t")))) : reduced.matches ? 1 : 0;
  /* the token stream of the hero */
  const toks = ["▁Refund", "Order", "▁payment", ":", "▁Order", "Service", "▁query", "▁passage", "▁vector", "▁BM", "25", "▁graph", "▁chunk", "▁cos", "θ", "▁RRF"];
  $("streamTrack").innerHTML = [...toks, ...toks].map((x, i) => `<span class="tok c${i % 4}">${x}</span>`).join("");
  $("lang").onchange = (e) => applyLang(e.target.value);
  $("theme").onclick = () => { applyTheme(state.theme === "dark" ? "light" : "dark"); draw(); };
  $("play").onclick = play; $("next").onclick = () => go(state.step + 1, 0); $("prev").onclick = () => go(state.step - 1, 0); $("restart").onclick = () => { go(state.step, 0); };
  $("scrub").oninput = (e) => { if (state.playing) stop(); state.t = +e.target.value / 1000; draw(); };
  $("speed").onchange = (e) => { state.speed = +e.target.value; };
  document.addEventListener("keydown", (e) => {
    if (e.target.closest("select, input[type=range], summary")) { if (e.key !== " ") return; }
    if (e.target.closest("button") && e.key === " ") return;
    if (e.key === " ") { e.preventDefault(); play(); } else if (e.key === "ArrowRight" && !e.target.closest("input")) go(state.step + 1, 0); else if (e.key === "ArrowLeft" && !e.target.closest("input")) go(state.step - 1, 0);
  });
  reduced.addEventListener("change", () => { stop(); if (reduced.matches) state.t = 1; $("reduced").hidden = !reduced.matches; $("play").disabled = reduced.matches; draw(); });
  document.addEventListener("visibilitychange", () => { if (document.hidden) stop(); });
  $("reduced").hidden = !reduced.matches; $("play").disabled = reduced.matches; $("speed").disabled = reduced.matches;
  applyLang(lang);
  if (reduced.matches) $("play").title = L("reduced");
}
let started = false;
const boot = () => { if (!started) { started = true; init(); } };
document.addEventListener("DOMContentLoaded", boot);
if (document.readyState !== "loading") boot();
