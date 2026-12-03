// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"use strict";
/* Storage, knowledge graph and the four search scenes (steps 6-11). Same contract as scenes1.js: scene(group, label) -> update(t). */
(() => {
  const { clamp, ease, seg, lerp, el, set, rect, text, line, path, fade, fmt, num, short, chColor } = Scn;
  const E = Engine, D = Demo;

  /* ================= 6. Storage ================= */
  Scenes.push((g, L) => {
    const c = D.chunks[1];
    const src = el("g", {}, g); rect(src, 16, 60, 182, 300, "card acc", 12); text(src, 30, 84, "chunk #2", "mono sm");
    const sa = text(src, 30, 112, "text", "xs dim"), sb = text(src, 30, 150, "search_text", "xs dim"), sc = text(src, 30, 230, "vector", "xs dim");
    text(src, 30, 128, short(c.text, 24), "mono xs"); text(src, 30, 168, "…RefundOrder", "mono xs"); text(src, 30, 182, "+ refund order", "mono xs acc");
    text(src, 30, 246, "384 × float32", "mono xs"); text(src, 30, 336, short(c.hash, 16), "mono xs dim");
    const panels = [
      { y: 12, name: "kn_chunks", note: "SQLite · PostgreSQL" },
      { y: 148, name: "kn_chunks_fts", note: "FTS5 · tsvector + GIN" },
      { y: 284, name: "kn_embeddings", note: "BLOB · pgvector" }
    ];
    const P = panels.map((p) => { const gr = el("g", {}, g); rect(gr, 250, p.y, 372, 124, "panel", 12); text(gr, 266, p.y + 24, p.name, "mono sm"); text(gr, 608, p.y + 24, p.note, "xs dim", "end"); return { gr, p }; });
    /* row in kn_chunks */
    const r1 = el("g", {}, g); rect(r1, 262, 42, 348, 28, "row", 6); text(r1, 274, 60, "ordinal 0 · lines 3–11", "mono xs"); text(r1, 598, 60, short(c.hash, 9), "mono xs acc", "end");
    const r1b = el("g", {}, g); rect(r1b, 262, 76, 348, 22, "row ghost", 6); rect(r1b, 262, 102, 348, 22, "row ghost", 6);
    /* inverted index postings */
    const toks = ["refund", "order", "refundorder", "payment", "gateway", "return"]; const tk = toks.map((w, i) => { const gr = el("g", {}, g), x = 262 + (i % 3) * 118, y = 178 + Math.floor(i / 3) * 34; rect(gr, x, y, 110, 28, "chip", 8); text(gr, x + 55, y + 18, w, "mono xs", "middle"); return { gr, i }; });
    text(g, 266, 258, "RefundOrder → " + E.splitIdentifier("RefundOrder") + " · term → c2", "mono xs dim");
    /* vector blob */
    const blob = []; for (let i = 0; i < 24; i++) blob.push(rect(g, 266 + i * 14, 322, 11, 24, "cellr", 2));
    const r = E.rng(11); const vals = blob.map(() => r() - 0.5);
    text(g, 266, 380, `UNIQUE (model_key, text_hash) · 384 × 4 = ${num(384 * 4)} ${L("s6_bytes")}`, "mono xs dim");
    const flows = [[198, 128, 262, 58], [198, 168, 262, 200], [198, 240, 262, 338]].map(([x1, y1, x2, y2]) => path(g, `M${x1} ${y1} C ${x1 + 30} ${y1}, ${x2 - 30} ${y2}, ${x2} ${y2}`, "edge guide"));
    const dot = [0, 1, 2].map(() => el("circle", { r: 4, class: "dot" }, g));
    const note = el("g", {}, g); rect(note, 16, 372, 182, 30, "pill muted", 15); text(note, 107, 391, `HNSW > ${num(E.K.hnswThreshold)}`, "pillt muted mono", "middle");
    return (t) => {
      fade(src, seg(t, 0, 0.1, ease.out));
      P.forEach((p, i) => fade(p.gr, seg(t, 0.02 + i * 0.03, 0.12 + i * 0.03, ease.out)));
      flows.forEach((f, i) => fade(f, 0.25 + 0.5 * seg(t, 0.12 + i * 0.1, 0.2 + i * 0.1)));
      dot.forEach((d, i) => { const u = seg(t, 0.15 + i * 0.12, 0.45 + i * 0.12); const L2 = flows[i]; const len = L2.getTotalLength ? L2.getTotalLength() : 100; const pt = L2.getPointAtLength ? L2.getPointAtLength(len * u) : { x: 0, y: 0 }; set(d, { cx: pt.x, cy: pt.y, opacity: u > 0 && u < 1 ? 1 : 0 }); });
      fade(r1, seg(t, 0.42, 0.55, ease.out)); fade(r1b, seg(t, 0.4, 0.5));
      tk.forEach(({ gr, i }) => { const u = seg(t, 0.52 + i * 0.05, 0.62 + i * 0.05, ease.out); fade(gr, u); set(gr, { transform: `translate(0,${(1 - u) * 8})` }); });
      blob.forEach((b, i) => { const u = seg(t, 0.72 + i * 0.008, 0.8 + i * 0.008, ease.out); set(b, { fill: vals[i] >= 0 ? "var(--ci-accent)" : "var(--ci-accent-2)", opacity: u * clamp(Math.abs(vals[i]) * 1.6 + 0.2, 0.2, 1) }); });
      fade(note, seg(t, 0.88, 1));
    };
  });

  /* ================= 7. Knowledge graph ================= */
  Scenes.push((g, L) => {
    const nodes = {
      doc: { x: 92, y: 78, label: "refunds.md", kind: "document" }, sec: { x: 92, y: 190, label: "Refund flow", kind: "section" },
      cls: { x: 318, y: 78, label: "OrderService", kind: "class" }, m: { x: 318, y: 190, label: "RefundOrder", kind: "method" },
      pg: { x: 538, y: 78, label: "PaymentGateway", kind: "class" }, rp: { x: 538, y: 190, label: "ReturnPayment", kind: "method" },
      tst: { x: 318, y: 310, label: "OrderServiceTests", kind: "class" }, ext: { x: 538, y: 310, label: "Stripe.Client", kind: "external" }
    };
    const order = ["doc", "sec", "cls", "m", "pg", "rp", "tst", "ext"];
    const edges = [
      { a: "doc", b: "sec", kind: "contains", cert: "ver", at: 0.2, p: [92, 100, 92, 168], l: [100, 138] },
      { a: "cls", b: "m", kind: "contains", cert: "ver", at: 0.24, p: [318, 100, 318, 168], l: [326, 138] },
      { a: "pg", b: "rp", kind: "contains", cert: "ver", at: 0.28, p: [538, 100, 538, 168], l: [546, 138] },
      { a: "m", b: "rp", kind: "calls", cert: "ver", at: 0.42, p: [382, 190, 474, 190], l: [428, 182], anchor: "middle" },
      { a: "tst", b: "m", kind: "calls", cert: "ver", at: 0.48, p: [318, 288, 318, 212], l: [326, 256] },
      { a: "rp", b: "ext", kind: "calls", cert: "ext", at: 0.58, p: [538, 212, 538, 288], l: [546, 256] },
      { a: "sec", b: "cls", kind: "mentions", cert: "inf", at: 0.8, p: [156, 182, 254, 94], l: null }
    ];
    const NG = {}; order.forEach((id, i) => {
      const n = nodes[id], gr = el("g", {}, g), w = 128, ext = n.kind === "external";
      rect(gr, -w / 2, -22, w, 44, ext ? "card ghost" : "card acc", 12);
      text(gr, 0, -4, n.kind, "xs dim mono", "middle"); text(gr, 0, 13, n.label, "mono sm", "middle");
      NG[id] = { gr, n, i };
    });
    const colorOf = { ver: "edge", ext: "edge ext", inf: "edge inf" };
    const E3 = edges.map((e) => {
      const [sx, sy, ex, ey] = e.p, p = path(g, `M${sx} ${sy} L${ex} ${ey}`, colorOf[e.cert] + " arrowed"); const len = Math.hypot(ex - sx, ey - sy) + 2;
      const lb = e.l ? text(g, e.l[0], e.l[1], e.kind, "xs mono dim", e.anchor || "start") : null;
      return { ...e, p, len, lb };
    });
    /* resolution badges */
    const badge = (x, y, w, s, cls) => { const gr = el("g", {}, g); rect(gr, x, y, w, 22, "pill " + cls, 11); text(gr, x + w / 2, y + 15, s, "pillt " + cls, "middle"); return gr; };
    const b1 = badge(392, 234, 110, L("s7_exact"), "ok");
    const bamb = el("g", {}, g); rect(bamb, 16, 262, 232, 66, "panel warnbox", 12); text(bamb, 28, 284, "Refund → " + L("s7_candidates"), "mono xs"); text(bamb, 28, 303, L("s7_ambiguous"), "xs warn"); text(bamb, 28, 319, "", "xs");
    const bext = text(g, 538, 346, L("s7_external"), "xs dim", "middle");
    const leg = el("g", {}, g); text(leg, 16, 400, "", "xs");
    const lg = [["edge", L("k_verified")], ["edge inf", L("k_inferred")]]; lg.forEach(([cls, lab], i) => { line(leg, 16 + i * 150, 396, 52 + i * 150, 396, cls.replace("edge", "ln edgeleg")); text(leg, 60 + i * 150, 400, lab, "xs dim"); });
    const mention = badge(162, 128, 86, "mentions", "viol");
    return (t) => {
      NG && order.forEach((id) => { const u = seg(t, 0.02 + NG[id].i * 0.02, 0.14 + NG[id].i * 0.02, ease.out); fade(NG[id].gr, u); set(NG[id].gr, { transform: `translate(${NG[id].n.x},${NG[id].n.y + (1 - u) * 14})` }); });
      E3.forEach((e) => { const u = seg(t, e.at, e.at + 0.14); set(e.p, { "stroke-dasharray": e.cert === "inf" ? "6 5" : e.cert === "ext" ? "2 5" : e.len, "stroke-dashoffset": e.cert === "inf" || e.cert === "ext" ? 0 : e.len * (1 - u), opacity: u > 0 ? Math.max(u, 0.01) : 0 }); e.p.classList.toggle("arrowed", u > 0.97); if (e.lb) fade(e.lb, u); });
      fade(b1, seg(t, 0.5, 0.58)); fade(bext, seg(t, 0.6, 0.7)); fade(bamb, seg(t, 0.66, 0.76));
      fade(mention, seg(t, 0.9, 0.98));
      fade(leg, seg(t, 0.1, 0.2));
    };
  });

  /* ================= 8. Vector search ================= */
  Scenes.push((g, L) => {
    const ox = 190, oy = 210, R = 148, ids = D.chunks.map((c) => c.id);
    const pt = (v, k = 1) => [ox + v[0] * R * k, oy - v[1] * R * k];
    el("circle", { cx: ox, cy: oy, r: R, class: "ring" }, g); line(g, ox - R - 10, oy, ox + R + 10, oy); line(g, ox, oy - R - 10, ox, oy + R + 10);
    text(g, ox, 400, L("s8_dims"), "xs dim", "middle");
    const P = ids.map((id, i) => {
      const [x, y] = pt(D.vec[id]), gr = el("g", {}, g), halo = el("circle", { cx: x, cy: y, r: 6, class: "halo" }, gr), dotc = el("circle", { cx: x, cy: y, r: 6, class: "pt" }, gr);
      const lx = x + (x > ox ? 10 : -10), anchor = x > ox ? "start" : "end"; text(gr, lx, y + 4, id, "mono xs", anchor);
      const ray = line(g, ox, oy, x, y, "ln ray"); return { id, gr, halo, dotc, ray, x, y };
    });
    const [qx, qy] = pt(D.vec.q); const qa = line(g, ox, oy, ox, oy, "arrow acc"); const ql = text(g, qx + 8, qy - 8, "q", "mono sm acc");
    const emb = text(g, 16, 26, "", "mono xs dim");
    /* list */
    const lx = 404; text(g, lx, 28, "cos(q, d) = q · d", "mono sm");
    const rows = ids.map((id, i) => { const gr = el("g", {}, g); rect(gr, lx, 0, 216, 44, "card", 9); text(gr, lx + 12, 17, id, "mono sm"); text(gr, lx + 12, 32, short(D.chunks[i].path, 30), "xs dim"); text(gr, lx + 204, 17, "", "mono sm acc", "end"); const bar = rect(gr, lx + 12, 37, 0, 3, "fillacc", 1.5); const tr = gr.lastChild; return { gr, id, i, bar, val: gr.children[3] }; });
    const rank = D.vecOrder; const k = 3;
    const note = text(g, lx, 410, `${L("s8_rerank")}`, "xs dim");
    return (t) => {
      const uq = seg(t, 0.04, 0.22, ease.out), a = D.angle.q * Math.PI / 180;
      set(qa, { x2: ox + Math.cos(a) * R * uq, y2: oy - Math.sin(a) * R * uq }); fade(ql, uq); emb.textContent = uq > 0.1 ? `embed("query: ${D.query}")` : "";
      const us = seg(t, 0.28, 0.58);
      P.forEach((p, i) => {
        const s = D.sim[p.id], on = clamp(us * 1.6 - i * 0.12), sh = clamp(s, 0, 1);
        fade(p.ray, on * 0.55); set(p.ray, { class: "ln ray" + (rank.indexOf(p.id) < k && us > 0.9 ? " top" : "") });
        set(p.dotc, { r: 6 + (us > 0.9 ? sh * 2.5 : 0) }); set(p.halo, { r: 6 + sh * 16 * us, opacity: sh * 0.45 * us });
        p.dotc.setAttribute("class", "pt" + (rank.indexOf(p.id) < k && seg(t, 0.62, 0.8) > 0.5 ? " top" : ""));
      });
      const ur = seg(t, 0.6, 0.86);
      rows.forEach((r, i) => {
        const y0 = 44 + i * 48, y1 = 44 + rank.indexOf(r.id) * 48, y = lerp(y0, y1, ur);
        set(r.gr, { transform: `translate(0,${y})` }); fade(r.gr, seg(t, 0.3 + i * 0.03, 0.4 + i * 0.03));
        const s = D.sim[r.id], u = seg(t, 0.34, 0.58); r.val.textContent = fmt(s * u, 3); set(r.bar, { width: clamp(s, 0, 1) * 192 * u });
        r.gr.firstChild.setAttribute("class", "card" + (rank.indexOf(r.id) < k && ur > 0.95 ? " acc" : ""));
      });
    };
  });

  /* ================= 9. Keyword search (BM25) ================= */
  Scenes.push((g, L) => {
    const K = D.kw, terms = D.queryTerms, ids = D.chunks.map((c) => c.id);
    const idfText = (v) => (v <= 1e-6 ? "1e-6" : fmt(v));
    const chips = terms.map((w, i) => { const gr = el("g", {}, g), x = 20 + i * 104; rect(gr, x, 12, 98, 28, "chip acc", 14); text(gr, x + 49, 31, w, "mono xs", "middle"); return gr; });
    text(g, 620, 31, `N = ${K.N} · avgdl = ${fmt(K.avg, 1)}`, "mono xs dim", "end");
    /* postings: a term of four or more characters also matches as a prefix */
    const idx = K.stats.map((s, i) => {
      const gr = el("g", {}, g), y = 50 + i * 37; rect(gr, 20, y, 600, 32, "card", 9);
      text(gr, 32, y + 14, s.term + (s.term.length >= 4 ? "*" : ""), "mono xs acc");
      text(gr, 32, y + 27, `n = ${s.n}  ·  idf = ln((${K.N}−${s.n}+0.5)/(${s.n}+0.5)) → ${idfText(s.idf)}`, "mono xs dim");
      D.chunks.filter((c) => c.tokens.some((x) => E.termMatches(s.term, x))).forEach((c, k) => { rect(gr, 466 + k * 25, y + 7, 22, 18, "pill ok", 8); text(gr, 477 + k * 25, y + 20, c.id, "pillt ok mono", "middle"); });
      return gr;
    });
    /* bars */
    const by0 = 224, bh = 28; text(g, 20, by0 - 10, L("s9_score"), "xs dim");
    const maxScore = Math.max(...K.rows.map((r) => r.score)), sc = 270 / maxScore;
    const B = ids.map((id, i) => {
      const y = by0 + i * bh, gr = el("g", {}, g), row = K.rows[i];
      text(gr, 20, y + 17, id, "mono xs"); const parts = row.parts.map((_, k) => rect(gr, 48, y + 6, 0, 16, "bar" + (k + 1), 3));
      const val = text(gr, 56, y + 18, "", "mono xs", "start"); return { gr, parts, val, row };
    });
    /* worked example: the best chunk */
    const best = K.rows.slice().sort((a, b) => b.score - a.score)[0], bc = D.chunks[best.i];
    const wx = el("g", {}, g); rect(wx, 396, 202, 224, 210, "panel", 12);
    text(wx, 408, 221, `${L("s9_worked")}: ${bc.id}`, "sm"); text(wx, 608, 221, `len = ${best.len}`, "mono xs dim", "end");
    best.parts.forEach((p, k) => {
      const yy = 240 + k * 37;
      rect(wx, 408, yy - 8, 8, 8, "bar" + (k + 1), 2);
      text(wx, 421, yy, `${p.term}  f = ${p.f}`, "mono xs acc");
      text(wx, 408, yy + 16, `${fmt(p.tf)} × ${idfText(p.idf)} = ${fmt(p.part)}`, "mono xs");
    });
    text(wx, 408, 401, `Σ = ${fmt(best.score)}`, "mono sm acc");
    text(g, 20, 408, `k₁ = ${E.K.bm25K1}  ·  b = ${E.K.bm25B}`, "mono xs dim");
    return (t) => {
      chips.forEach((c, i) => fade(c, seg(t, 0.02 + i * 0.03, 0.12 + i * 0.03, ease.out)));
      idx.forEach((c, i) => { const u = seg(t, 0.12 + i * 0.06, 0.24 + i * 0.06, ease.out); fade(c, u); set(c, { transform: `translate(0,${(1 - u) * 8})` }); });
      B.forEach((b, i) => {
        const u = seg(t, 0.36 + i * 0.05, 0.62 + i * 0.05); let x = 48;
        b.row.parts.forEach((p, k) => { const w = p.part * sc * u; set(b.parts[k], { x, width: w }); x += w; });
        b.val.setAttribute("x", x + 8); b.val.textContent = b.row.score > 0 ? fmt(b.row.score * u) : "0"; fade(b.gr, 0.4 + 0.6 * seg(t, 0.32 + i * 0.05, 0.42 + i * 0.05));
      });
      fade(wx, seg(t, 0.62, 0.8, ease.out));
    };
  });

  /* ================= 10. Reciprocal rank fusion ================= */
  Scenes.push((g, L) => {
    const lists = [{ name: L("s10_keyword"), ids: D.kwOrder, x: 20, cls: "bar1" }, { name: L("s10_vector"), ids: D.vecOrder, x: 164, cls: "bar2" }];
    const fusedX = 330, fw = 290, rowH = 50, topY = 52;
    lists.forEach((l) => { rect(g, l.x, 21, 9, 9, l.cls, 2); text(g, l.x + 15, 30, l.name, "xs dim"); });
    text(g, fusedX, 30, L("s10_fused"), "xs dim");
    const chipsL = []; lists.forEach((l, li) => l.ids.forEach((id, r) => { const gr = el("g", {}, g); rect(gr, l.x, topY + r * 38, 128, 30, "chip", 8); text(gr, l.x + 10, topY + r * 38 + 20, `${r + 1}`, "mono xs dim"); text(gr, l.x + 30, topY + r * 38 + 20, id, "mono sm"); text(gr, l.x + 120, topY + r * 38 + 20, `1/${E.K.rrfK + r + 1}`, "mono xs acc", "end"); chipsL.push({ gr, li, r, id }); }));
    const finalOrder = D.fusedOrder, arrival = [...new Set([...D.kwOrder, ...D.vecOrder])];
    const maxS = Math.max(...D.fused.values()), sc = 150 / maxS;
    const F = D.chunks.map((c) => {
      const gr = el("g", {}, g); rect(gr, fusedX, 0, fw, 42, "card", 10); text(gr, fusedX + 12, 17, c.id, "mono sm"); text(gr, fusedX + 44, 17, short(c.path, 28), "xs dim");
      const a = rect(gr, fusedX + 12, 26, 0, 8, "bar1", 4), b = rect(gr, fusedX + 12, 26, 0, 8, "bar2", 4), v = text(gr, fusedX + fw - 12, 38, "", "mono xs acc", "end");
      const kr = D.kwOrder.indexOf(c.id), vr = D.vecOrder.indexOf(c.id);
      return { gr, id: c.id, a, b, v, pa: kr >= 0 ? E.rrfTerm(kr + 1) : 0, pb: vr >= 0 ? E.rrfTerm(vr + 1) : 0 };
    });
    text(g, 20, 396, `score(d) = Σ 1 / (k + rank)   k = ${E.K.rrfK}`, "mono xs dim");
    const dots = chipsL.map(() => el("circle", { r: 4, class: "dot" }, g));
    const rowY = (i) => topY - 6 + i * (rowH - 4);
    return (t) => {
      chipsL.forEach((c, i) => { fade(c.gr, seg(t, 0.0 + i * 0.01, 0.1 + i * 0.01, ease.out) * (1 - 0.5 * seg(t, 0.4, 0.5))); });
      const mv = seg(t, 0.2, 0.55);
      F.forEach((f, i) => {
        const arr = arrival.indexOf(f.id), fin = finalOrder.indexOf(f.id), u = seg(t, 0.12 + arr * 0.04, 0.24 + arr * 0.04, ease.out);
        const reorder = seg(t, 0.72, 0.95), y = lerp(rowY(arr), rowY(fin), reorder);
        set(f.gr, { transform: `translate(0,${y + (1 - u) * 12})` }); fade(f.gr, u);
        const ua = seg(t, 0.28 + arr * 0.03, 0.5), ub = seg(t, 0.38 + arr * 0.03, 0.62);
        set(f.a, { width: f.pa * sc * ua }); set(f.b, { x: fusedX + 12 + f.pa * sc * ua, width: f.pb * sc * ub }); f.v.textContent = fmt(f.pa * ua + f.pb * ub, 5);
      });
      chipsL.forEach((c, i) => {
        const dst = F.find((f) => f.id === c.id), arr = arrival.indexOf(c.id), l = lists[c.li];
        const u = seg(t, 0.2 + i * 0.03, 0.45 + i * 0.03); const sx = l.x + 128, sy = topY + c.r * 38 + 15, tx = fusedX, ty = rowY(arr) + 30;
        set(dots[i], { cx: lerp(sx, tx, u), cy: lerp(sy, ty, ease.io(u)) - Math.sin(u * Math.PI) * 14, opacity: u > 0 && u < 1 ? 1 : 0 });
      });
    };
  });

  /* ================= 11. Defining-document boost, test-file prior, entity ranking ================= */
  Scenes.push((g, L) => {
    const base = D.fused, boost = E.definingBoost(), fac = E.testFactor();
    const c2 = "c2", c5 = "c5";
    const afterBoost = new Map([...base].map(([k, v]) => [k, k === c2 ? v + boost : v]));
    const final = new Map([...afterBoost].map(([k, v]) => [k, k === c5 ? v * fac : v]));
    const finalOrder = [...final.keys()].sort((a, b) => final.get(b) - final.get(a) || a.localeCompare(b)), startOrder = D.fusedOrder;
    const maxS = Math.max(...final.values(), ...base.values()), sc = 170 / maxS, rowH = 50, topY = 44;
    text(g, 16, 28, L("s11_results"), "xs dim");
    const F = D.chunks.map((c) => {
      const gr = el("g", {}, g); rect(gr, 16, 0, 372, 44, "card", 10); text(gr, 28, 18, c.id, "mono sm"); text(gr, 60, 18, short(c.path, 24), "xs dim");
      const a = rect(gr, 28, 28, 0, 8, "bar1", 4), tag = el("g", {}, gr); const v = text(gr, 376, 38, "", "mono xs acc", "end");
      if (c.id === c2) { rect(tag, 246, 6, 130, 20, "pill ok", 10); text(tag, 311, 20, "+" + fmt(boost, 4), "pillt ok mono", "middle"); }
      if (c.id === c5) { rect(tag, 246, 6, 130, 20, "pill warn", 10); text(tag, 311, 20, "× " + fmt(fac, 2) + " " + L("s11_test"), "pillt warn mono", "middle"); }
      return { gr, id: c.id, a, tag, v };
    });
    /* entities */
    const ex = 412; text(g, ex, 28, L("s11_entities") + " “refund”", "xs dim");
    rect(g, ex, 36, 208, 20, "colhead", 4); text(g, ex + 132, 50, "tier·kt·len", "xs mono dim");
    const ranked = E.rankEntities(D.entities, "refund"), unsorted = D.entities;
    const EN = unsorted.map((e) => {
      const gr = el("g", {}, g); rect(gr, ex, 0, 208, 40, "card", 9);
      const rk = ranked.find((r) => r.name === e.name);
      text(gr, ex + 8, 16, e.name, "mono xs"); text(gr, ex + 8, 32, e.kind, "xs dim mono");
      text(gr, ex + 132, 32, `${rk.tier} · ${rk.kt} · ${rk.len}`, "mono xs acc");
      return { gr, name: e.name, rk };
    });
    text(g, ex, 396, "ORDER BY tier, kt, len, certainty", "mono xs dim");
    const rowY = (i) => topY + i * (rowH - 2);
    return (t) => {
      const ub = seg(t, 0.18, 0.36), ut = seg(t, 0.42, 0.6), ur = seg(t, 0.68, 0.9);
      F.forEach((f) => {
        const i0 = startOrder.indexOf(f.id), i1 = finalOrder.indexOf(f.id), y = lerp(rowY(i0), rowY(i1), ur);
        const v = f.id === c2 ? base.get(f.id) + boost * ub : f.id === c5 ? base.get(f.id) * (1 - (1 - fac) * ut) : base.get(f.id);
        set(f.gr, { transform: `translate(0,${y})` }); fade(f.gr, seg(t, 0.0 + i0 * 0.02, 0.1 + i0 * 0.02, ease.out));
        set(f.a, { width: v * sc }); f.v.textContent = fmt(v, 5);
        fade(f.tag, f.id === c2 ? ub : f.id === c5 ? ut : 0);
      });
      EN.forEach((e) => { const i0 = unsorted.findIndex((x) => x.name === e.name), i1 = ranked.findIndex((x) => x.name === e.name), uu = seg(t, 0.5, 0.85); set(e.gr, { transform: `translate(0,${60 + lerp(i0, i1, uu) * 44})` }); fade(e.gr, seg(t, 0.04 + i0 * 0.03, 0.14 + i0 * 0.03, ease.out)); });
    };
  });
})();
