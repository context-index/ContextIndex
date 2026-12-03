// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"use strict";
/* Scene library and the ingest scenes (steps 1-5). A scene is a pure function of its progress t in [0,1]: scrubbing, replaying and the
   reduced-motion frame (t = 1) all use the same drawing code. Canvas: 640 x 420. */
const Scn = (() => {
  const NS = "http://www.w3.org/2000/svg";
  const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
  const ease = { io: (t) => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2), out: (t) => 1 - Math.pow(1 - t, 3), in: (t) => t * t * t, lin: (t) => t };
  const seg = (t, a, b, f = ease.io) => f(clamp((t - a) / (b - a)));
  const lerp = (a, b, u) => a + (b - a) * u;
  const el = (tag, attrs = {}, parent, text) => {
    const n = document.createElementNS(NS, tag);
    for (const k in attrs) n.setAttribute(k, attrs[k]);
    if (text !== undefined) n.textContent = text;
    if (parent) parent.appendChild(n);
    return n;
  };
  const set = (n, attrs) => { for (const k in attrs) n.setAttribute(k, attrs[k]); return n; };
  const rect = (p, x, y, w, h, cls, r = 6) => el("rect", { x, y, width: w, height: h, rx: r, class: cls }, p);
  const text = (p, x, y, s, cls = "", anchor = "start") => el("text", { x, y, class: "t " + cls, "text-anchor": anchor }, p, s);
  const line = (p, x1, y1, x2, y2, cls = "ln") => el("line", { x1, y1, x2, y2, class: cls }, p);
  const path = (p, d, cls) => el("path", { d, class: cls }, p);
  const fade = (n, o) => n.setAttribute("opacity", String(o));
  const fmt = (n, d = 3) => n.toFixed(d);
  const num = (n) => n.toLocaleString("en-US");
  const short = (s, n) => (s.length > n ? s.slice(0, n - 1) + "…" : s);
  const chColor = (i) => `var(--ci-chart-${(i % 4) + 1})`;
  return { NS, clamp, ease, seg, lerp, el, set, rect, text, line, path, fade, fmt, num, short, chColor };
})();

const Scenes = [];
(() => {
  const { clamp, ease, seg, lerp, el, set, rect, text, line, path, fade, fmt, num, short, chColor } = Scn;
  const E = Engine, D = Demo;

  /* ================= 1. Scan: change detection ================= */
  Scenes.push((g, L) => {
    const rows = D.files, y0 = 54, rh = 34;
    text(g, 24, 26, "path", "dim mono"); text(g, 336, 26, L("s1_stored"), "dim"); text(g, 418, 26, L("s1_now"), "dim"); text(g, 520, 26, "", "dim");
    line(g, 20, 36, 620, 36);
    const beam = rect(g, 16, y0 - 6, 608, rh - 2, "beam", 8);
    const R = rows.map((f, i) => {
      const y = y0 + i * rh, gr = el("g", {}, g);
      rect(gr, 20, y - 6, 600, rh - 6, "card", 8);
      const icon = el("path", { d: `M30 ${y + 1} h9 l5 5 v11 h-14 z`, class: "ico" }, gr);
      text(gr, 54, y + 14, f.path, "mono sm");
      const a = text(gr, 336, y + 14, f.state === "new" ? "—" : f.token, "mono sm dim");
      const b = text(gr, 418, y + 14, f.state === "deleted" ? "—" : f.newToken, "mono sm");
      const badge = el("g", {}, gr);
      const col = { unchanged: "muted", changed: "warn", new: "viol", deleted: "err" }[f.state];
      rect(badge, 508, y - 2, 100, 22, "pill " + col, 11);
      text(badge, 558, y + 13, L("k_" + f.state), "pillt " + col, "middle");
      return { gr, a, b, badge, y, f };
    });
    const qy = y0 + rows.length * rh + 14;
    rect(g, 20, qy, 600, 54, "lane", 10);
    text(g, 32, qy + 17, L("s1_queue"), "dim sm");
    const cards = rows.filter((f) => f.state === "changed" || f.state === "new").map((f, k) => {
      const gc = el("g", {}, g); rect(gc, 0, 0, 160, 24, "card acc", 8); el("path", { d: "M10 6 h8 l4 4 v9 h-12 z", class: "ico" }, gc); text(gc, 30, 16, short(f.path.split("/").pop(), 18), "mono sm");
      return { gc, f, k, row: rows.indexOf(f) };
    });
    const sum = text(g, 608, qy + 17, "", "dim sm", "end");
    return (t) => {
      const sweep = seg(t, 0.03, 0.62, ease.lin);
      set(beam, { y: y0 - 6 + clamp(sweep * rows.length, 0, rows.length - 0.01) * rh, opacity: sweep > 0 && sweep < 1 ? 1 : 0 });
      R.forEach((r, i) => {
        const reveal = seg(t, 0.03 + i * 0.075, 0.03 + i * 0.075 + 0.08, ease.out);
        fade(r.gr, 0.15 + 0.85 * reveal); fade(r.badge, seg(t, 0.07 + i * 0.075, 0.14 + i * 0.075, ease.out));
        const after = seg(t, 0.7, 0.85);
        if (r.f.state === "unchanged") fade(r.gr, lerp(0.15 + 0.85 * reveal, 0.45, after));
        if (r.f.state === "deleted") fade(r.gr, lerp(0.15 + 0.85 * reveal, 0.4, after));
      });
      cards.forEach((c) => {
        const u = seg(t, 0.68 + c.k * 0.07, 0.9 + c.k * 0.04), sx = 54, sy = R[c.row].y - 4, tx = 112 + c.k * 170, ty = qy + 22;
        const x = lerp(sx, tx, u), y = lerp(sy, ty, u);
        set(c.gc, { transform: `translate(${x},${y})`, opacity: u > 0 ? 1 : 0 });
      });
      sum.textContent = t > 0.9 ? ["unchanged", "changed", "new", "deleted"].map((k) => `${L("k_" + k)} ${rows.filter((f) => f.state === k).length}`).join(" · ") : "";
    };
  });

  /* ================= 2. Parse: analyzer reads structure ================= */
  Scenes.push((g, L) => {
    const lines = D.csharp, lh = 21, cy0 = 54;
    rect(g, 16, 14, 404, 392, "panel", 12); text(g, 30, 36, "OrderService.cs", "mono sm dim");
    const kw = /\b(namespace|public|class|async|Task|var|await)\b/g;
    const ln = lines.map((s, i) => {
      const y = cy0 + i * lh, gr = el("g", {}, g);
      text(gr, 28, y + 14, String(i + 1), "mono xs dim", "start");
      const tx = el("text", { x: 50, y: y + 14, class: "t mono xs code code2" }, gr);
      let last = 0; for (const m of s.matchAll(kw)) { if (m.index > last) el("tspan", {}, tx, s.slice(last, m.index)); el("tspan", { class: "kw" }, tx, m[0]); last = m.index + m[0].length; }
      if (last < s.length) el("tspan", {}, tx, s.slice(last));
      tx.setAttribute("xml:space", "preserve"); tx.style.whiteSpace = "pre";
      return gr;
    });
    const beam = rect(g, 20, cy0, 396, lh, "beam", 4);
    const br = (a, b, cls) => rect(g, 22, cy0 + (a - 1) * lh + 2, 4, (b - a + 1) * lh - 4, "bracket " + cls, 2);
    const brClass = br(3, 11, "c1"), brMethod = br(5, 10, "c2"), brCall = br(9, 9, "c3");
    /* tree */
    const nodes = [
      { id: "doc", x: 524, y: 52, w: 180, label: "OrderService.cs", kind: "document", at: 0.1 },
      { id: "cls", x: 524, y: 124, w: 180, label: "OrderService", kind: "class", at: 0.3 },
      { id: "m", x: 524, y: 196, w: 180, label: "RefundOrder", kind: "method", at: 0.5 },
      { id: "rp", x: 524, y: 268, w: 180, label: "ReturnPayment", kind: "method", at: 0.7 }
    ];
    const edges = [["doc", "cls", "contains", 0.3], ["cls", "m", "contains", 0.5], ["m", "rp", "calls", 0.72]];
    const N = {}; nodes.forEach((n) => {
      const gr = el("g", {}, g); rect(gr, n.x - n.w / 2, n.y - 20, n.w, 40, "card acc", 10);
      text(gr, n.x - n.w / 2 + 12, n.y - 3, n.kind, "xs dim mono"); text(gr, n.x - n.w / 2 + 12, n.y + 13, n.label, "mono sm");
      N[n.id] = { gr, n };
    });
    const E2 = edges.map(([a, b, kind, at]) => {
      const A = N[a].n, B = N[b].n, p = path(g, `M${A.x} ${A.y + 20} L${B.x} ${B.y - 20}`, kind === "calls" ? "edge calls" : "edge");
      const lb = text(g, A.x + 10, (A.y + B.y) / 2 + 4, kind, "xs mono dim");
      return { p, lb, at, len: 52 };
    });
    const link = (br2, y, to) => path(g, "", "edge guide");
    const strip = { cls: 1, m: 2, rp: 3 }; for (const id in strip) el("rect", { x: N[id].n.x - N[id].n.w / 2, y: N[id].n.y - 20, width: 5, height: 40, rx: 2, fill: `var(--ci-chart-${strip[id]})` }, N[id].gr);
    const guides = [];
    const cert = el("g", {}, g); rect(cert, 434, 316, 190, 90, "panel", 12);
    text(cert, 448, 338, `${L("k_entities")} 3 · ${L("k_relations")} 3`, "sm");
    rect(cert, 448, 348, 92, 22, "pill ok", 11); text(cert, 494, 363, L("k_verified"), "pillt ok", "middle");
    text(cert, 548, 363, "Roslyn", "xs dim mono");
    text(cert, 448, 392, "line · start–end", "xs dim mono");
    return (t) => {
      const s = seg(t, 0.02, 0.8, ease.lin), cur = clamp(Math.floor(s * lines.length), 0, lines.length - 1);
      set(beam, { y: cy0 + cur * lh, opacity: s > 0 && s < 1 ? 1 : 0 });
      ln.forEach((n, i) => fade(n, 0.45 + 0.55 * (i <= cur || t > 0.82 ? 1 : 0)));
      [[brClass, 0.28, 0.3], [brMethod, 0.46, 0.5], [brCall, 0.66, 0.7]].forEach(([b, a, c]) => fade(b, seg(t, a, c + 0.04, ease.out)));
      nodes.forEach((n) => { const u = seg(t, n.at - 0.02, n.at + 0.1, ease.out); fade(N[n.id].gr, u); N[n.id].gr.setAttribute("transform", `translate(0,${(1 - u) * 10})`); });
      guides.forEach((q) => fade(q.p, seg(t, q.at - 0.04, q.at + 0.06)));
      E2.forEach((e) => { const u = seg(t, e.at, e.at + 0.12); set(e.p, { "stroke-dasharray": e.len, "stroke-dashoffset": e.len * (1 - u) }); fade(e.lb, u); });
      fade(cert, seg(t, 0.78, 0.95, ease.out));
    };
  });

  /* ================= 3. Chunking ================= */
  Scenes.push((g, L) => {
    const md = D.md, ch = D.mdChunks, x0 = 28, y0 = 26, step = 4.3, maxW = 230;
    const chunkOf = (ln) => ch.findIndex((c) => ln >= c.s && ln <= c.e);
    const atomic = (ln) => D.mdSecs.some((s) => s.kind === "code" && ln >= s.s && ln <= s.e);
    const bars = md.map((s, i) => {
      const w = s.trim() ? Math.max(6, (s.length / 80) * maxW) : 0, head = /^#{1,3} /.test(s);
      const r = rect(g, x0, y0 + i * step, w || 0.1, 3, "bar", 1.5);
      r.setAttribute("opacity", "0.25"); if (head) r.setAttribute("class", "bar head");
      return { r, w, head, i, ci: chunkOf(i + 1), code: atomic(i + 1) };
    });
    const cur = rect(g, x0 - 8, y0, maxW + 16, 4, "beam", 2);
    /* chunk cards */
    const cx = 320, cw = 300, ch0 = 28, chh = 58;
    const reasonKey = { heading: "r_heading", target: "r_target", split: "r_split", end: "r_end", gap: "r_target" };
    const cards = ch.map((c, i) => {
      const y = ch0 + i * (chh + 6), gr = el("g", {}, g);
      rect(gr, cx, y, cw, chh, "card", 10); el("rect", { x: cx, y, width: 5, height: chh, rx: 2, fill: chColor(i) }, gr);
      text(gr, cx + 16, y + 18, `#${i + 1}`, "mono sm"); text(gr, cx + 44, y + 18, short(c.path, 34), "xs dim");
      text(gr, cx + cw - 12, y + 18, `${c.s}–${c.e}`, "xs dim mono", "end");
      const tr = rect(gr, cx + 16, y + 28, 260, 7, "track", 3.5), fill = el("rect", { x: cx + 16, y: y + 28, width: 0, height: 7, rx: 3.5, fill: chColor(i) }, gr);
      const sx = (v) => cx + 16 + (v / E.K.chunkMax) * 260;
      line(gr, sx(E.K.chunkTarget), y + 25, sx(E.K.chunkTarget), y + 38, "ln mark"); line(gr, sx(E.K.chunkMax), y + 25, sx(E.K.chunkMax), y + 38, "ln mark");
      const chars = text(gr, cx + 16, y + 52, "", "mono xs"), why = text(gr, cx + cw - 12, y + 52, L(reasonKey[c.reason]), "xs dim", "end");
      return { gr, fill, chars, c, sx, why };
    });
    text(g, cx + 16 + (E.K.chunkTarget / E.K.chunkMax) * 260, ch0 + ch.length * (chh + 6) + 6, num(E.K.chunkTarget) + " " + L("s3_target"), "xs dim", "middle");
    text(g, cx + 16 + 260, ch0 + ch.length * (chh + 6) + 6, num(E.K.chunkMax) + " " + L("s3_max"), "xs dim", "end");
    return (t) => {
      const s = seg(t, 0.04, 0.86, ease.lin), pos = s * md.length;
      set(cur, { y: y0 + pos * step - 0.5, opacity: s > 0 && s < 1 ? 1 : 0 });
      bars.forEach((b) => {
        const on = b.i < pos; const col = chColor(Math.max(0, b.ci));
        set(b.r, { opacity: on ? (b.head ? 1 : 0.9) : 0.22, fill: on ? col : "var(--ci-text-dim)" }); if (b.code && on) b.r.style.filter = "brightness(1.15)";
      });
      cards.forEach((cd, i) => {
        const c = cd.c, done = clamp((pos - c.s + 1) / (c.e - c.s + 1)), shown = seg(done, 0, 0.12, ease.out);
        fade(cd.gr, 0.25 + 0.75 * shown);
        const v = c.chars * ease.io(done); set(cd.fill, { width: Math.max(0, (v / E.K.chunkMax) * 260) });
        cd.chars.textContent = done > 0 ? `${num(Math.round(v))} ${L("s3_chars")}` : "";
        fade(cd.why, seg(done, 0.9, 1));
      });
    };
  });

  /* ================= 4. Embedding input, tokens, hash ================= */
  /* Illustrative pieces: words split at capitals and punctuation, "▁" marks a word start. The model's tokenizer (SentencePiece Unigram) uses its own vocabulary. */
  const pieces = (str) => {
    const out = []; const re = /[A-Z][a-z]+|[a-z]+|[A-Z]+(?![a-z])|\d+|[^\sA-Za-z\d]/g; let m;
    while ((m = re.exec(str))) { const start = m.index === 0 || /\s/.test(str[m.index - 1]); out.push((start && /[A-Za-z\d]/.test(m[0][0]) ? "▁" : "") + m[0]); }
    return out;
  };
  Scenes.push((g, L) => {
    const c = D.chunks[1], prefix = "passage: ", full = prefix + c.embedText;
    const srcs = [[24, L("s4_title"), c.title, 150], [186, L("s4_heading"), c.heading, 190], [388, L("s4_text"), short(c.text, 24), 228]];
    const S = srcs.map(([x, lab, val, w]) => { const gr = el("g", {}, g); rect(gr, x, 16, w, 44, "card", 10); text(gr, x + 10, 33, lab, "xs dim"); text(gr, x + 10, 51, short(val, Math.floor(w / 7)), "mono sm"); return gr; });
    const comp = el("g", {}, g); rect(comp, 24, 84, 592, 42, "card acc", 10); text(comp, 34, 101, L("s4_composed"), "xs dim");
    text(comp, 34, 118, short(prefix + c.title + " > " + c.heading + " ⏎ " + c.text, 76), "mono sm");
    const toks = ["<s>", ...pieces(full).slice(0, 27), "…", "</s>"];
    const chipG = el("g", {}, g); const cp = []; let cx = 24, cyy = 154;
    text(g, 24, 150, L("s4_tokens"), "xs dim");
    cyy = 162;
    toks.forEach((tk, i) => { const w = 14 + tk.length * 7.2; if (cx + w > 616) { cx = 24; cyy += 28; } const gr = el("g", {}, chipG); rect(gr, cx, cyy, w, 22, i === 0 || tk === "</s>" ? "chip sp" : "chip", 11); text(gr, cx + w / 2, cyy + 15, tk, "mono xs", "middle"); cp.push(gr); cx += w + 5; });
    const by = cyy + 42;
    /* gauge */
    const est = E.estimateTokens(c.embedText);
    rect(g, 24, by, 280, 78, "panel", 12); text(g, 38, by + 22, `|text| = ${full.length - prefix.length}`, "mono sm"); text(g, 38, by + 42, `max(1, ⌊${full.length - prefix.length}/4⌋) = ${est}`, "mono sm acc");
    text(g, 38, by + 60, L("s4_est"), "xs dim");
    const gx = 38, gw = 252; rect(g, gx, by + 66, gw, 5, "track", 2.5); const gf = rect(g, gx, by + 66, 0, 5, "fillacc", 2.5); line(g, gx + gw, by + 62, gx + gw, by + 75, "ln mark"); text(g, gx + gw, by + 58, "512", "xs dim mono", "end");
    /* hash */
    rect(g, 320, by, 296, 78, "panel", 12); text(g, 334, by + 20, "SHA-256", "xs dim mono");
    const hx = text(g, 334, by + 42, "", "mono sm acc");
    const cache = el("g", {}, g); rect(cache, 334, by + 50, 268, 20, "pill muted", 10); const ct = text(cache, 468, by + 64, "", "pillt muted", "middle");
    return (t) => {
      S.forEach((s, i) => { const u = seg(t, 0.0 + i * 0.05, 0.12 + i * 0.05, ease.out); fade(s, u); const m = seg(t, 0.2, 0.34); set(s, { transform: `translate(0,${m * 8})` }); fade(s, u * (1 - m * 0.55)); });
      fade(comp, seg(t, 0.2, 0.34, ease.out));
      cp.forEach((n, i) => { const u = seg(t, 0.36 + (i / cp.length) * 0.3, 0.4 + (i / cp.length) * 0.3 + 0.05, ease.out); fade(n, u); set(n, { transform: `translate(0,${(1 - u) * 8})` }); });
      set(gf, { width: (clamp(est / 512) * 252) * seg(t, 0.55, 0.75) });
      /* hash digits settle left to right */
      const u = seg(t, 0.68, 0.92, ease.lin), hash = c.hash.slice(0, 16), settled = Math.floor(u * hash.length);
      const rnd = E.rng(Math.floor(t * 40) + 1); let hs = "";
      for (let i = 0; i < hash.length; i++) hs += i < settled ? hash[i] : u > 0 ? "0123456789abcdef"[Math.floor(rnd() * 16)] : "·";
      hx.textContent = hs + "…"; fade(hx, u > 0 ? 1 : 0.3);
      ct.textContent = u >= 1 ? `(model, hash) → ${L("s4_miss")}` : ""; fade(cache, seg(t, 0.92, 1));
    };
  });

  /* ================= 5. Model, pooling, L2 normalisation ================= */
  Scenes.push((g, L) => {
    const T = 7, Dm = 12, labs = ["<s>", "▁passage", ":", "▁Order", "Service", ">", "</s>"], r = E.rng(7);
    const H0 = Array.from({ length: T }, () => Array.from({ length: Dm }, () => (r() - 0.5) * 1.6));
    const H1 = H0.map((row, i) => row.map((v, d) => 0.45 * v + 0.55 * (H0[(i + 1) % T][d] * 0.5 + H0[(i + T - 1) % T][d] * 0.5) + 0.35 * Math.sin(d + i * 0.7)));
    const v = E.pool("mean", H1), n0 = E.norm(v), vn = E.finish(v.slice());
    const cell = 17, gx = 172, gy = 52;
    const col = (x) => (x >= 0 ? "var(--ci-accent)" : "var(--ci-accent-2)");
    text(g, gx, 30, L("s5_tokens"), "xs dim");
    const grid = [];
    for (let i = 0; i < T; i++) { text(g, gx - 8, gy + i * (cell + 3) + 13, labs[i], "mono xs dim", "end"); for (let d = 0; d < Dm; d++) grid.push({ i, d, r: rect(g, gx + d * (cell + 2), gy + i * (cell + 3), cell, cell, "cellr", 3) }); }
    /* attention arcs */
    const arcs = []; for (let i = 0; i < T; i++) for (const j of [i + 1, i + 2]) if (j < T) arcs.push(path(g, `M${gx + Dm * (cell + 2) + 6} ${gy + i * (cell + 3) + 8} C ${gx + Dm * (cell + 2) + 40} ${gy + i * (cell + 3) + 8}, ${gx + Dm * (cell + 2) + 40} ${gy + j * (cell + 3) + 8}, ${gx + Dm * (cell + 2) + 6} ${gy + j * (cell + 3) + 8}`, "arc"));
    const sy0 = gy + T * (cell + 3) + 20;
    text(g, 24, sy0 + 12, L("s5_pool"), "sm"); text(g, 24, sy0 + 30, "v = (1/T) Σ hₜ", "mono xs dim");
    const poolCells = Array.from({ length: Dm }, (_, d) => rect(g, gx + d * (cell + 2), sy0, cell, cell, "cellr", 3));
    const ny = sy0 + 50; text(g, 24, ny + 12, L("s5_norm"), "sm"); text(g, 24, ny + 30, "v̂ = v / ‖v‖₂", "mono xs dim");
    const normCells = Array.from({ length: Dm }, (_, d) => rect(g, gx + d * (cell + 2), ny, cell, cell, "cellr", 3));
    const nv = text(g, gx + Dm * (cell + 2) + 14, sy0 + 13, "", "mono sm"), nn = text(g, gx + Dm * (cell + 2) + 14, ny + 13, "", "mono sm acc");
    text(g, 24, 404, L("s5_dims"), "xs dim");
    /* right side: unit circle illustrating v and v̂ lengths */
    const ox = 566, oy = 196, rad = 58; el("circle", { cx: ox, cy: oy, r: rad, class: "ring" }, g); line(g, ox - rad - 10, oy, ox + rad + 10, oy); line(g, ox, oy - rad - 10, ox, oy + rad + 10);
    const a = Math.atan2(vn[1] + 0.3, vn[0] + 0.5) - 0.3;
    const vlen = Math.min(rad * 0.9, n0 * rad), arrowV = line(g, ox, oy, ox, oy, "arrow dim"), arrowN = line(g, ox, oy, ox, oy, "arrow acc");
    const lab = text(g, ox, oy + rad + 24, "", "mono xs", "middle");
    const paint = (r2, x, a2) => set(r2, { fill: col(x), opacity: clamp(Math.abs(x) * 0.9 + 0.08, 0.1, 1) });
    return (t) => {
      const u1 = seg(t, 0.05, 0.3), u2 = seg(t, 0.32, 0.5), u3 = seg(t, 0.55, 0.75), u4 = seg(t, 0.78, 0.95);
      grid.forEach(({ i, d, r: rr }) => { const base = H0[i][d] * (1 - u2) + H1[i][d] * u2; paint(rr, base); fade(rr, clamp(Math.abs(base) * 0.9 + 0.08, 0.1, 1) * (0.2 + 0.8 * seg(t, 0.0 + i * 0.02, 0.1 + i * 0.02))); });
      arcs.forEach((p, k) => { const u = seg(t, 0.2 + (k % 6) * 0.015, 0.34); fade(p, u * (1 - seg(t, 0.5, 0.6)) * 0.9); });
      poolCells.forEach((c, d) => { paint(c, v[d]); fade(c, seg(t, 0.55 + d * 0.012, 0.6 + d * 0.012) * clamp(Math.abs(v[d]) * 1.4 + 0.12, 0.15, 1)); });
      normCells.forEach((c, d) => { paint(c, vn[d]); fade(c, seg(t, 0.8 + d * 0.01, 0.85 + d * 0.01) * clamp(Math.abs(vn[d]) * 1.4 + 0.12, 0.15, 1)); });
      nv.textContent = u3 > 0.95 ? `‖v‖ = ${fmt(n0)}` : ""; nn.textContent = u4 > 0.95 ? `‖v̂‖ = ${fmt(E.norm(vn))}` : "";
      const ang = a, l1 = vlen * u3, l2 = rad * u4;
      set(arrowV, { x2: ox + Math.cos(ang) * l1, y2: oy - Math.sin(ang) * l1 }); set(arrowN, { x2: ox + Math.cos(ang) * (u4 > 0 ? lerp(l1, rad, u4) : 0), y2: oy - Math.sin(ang) * (u4 > 0 ? lerp(l1, rad, u4) : 0) });
      lab.textContent = u4 > 0.95 ? "‖v̂‖ = 1" : u3 > 0.5 ? `‖v‖ = ${fmt(n0, 2)}` : "";
    };
  });
})();
