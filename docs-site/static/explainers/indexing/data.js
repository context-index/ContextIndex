// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"use strict";
/* One small example project ("acme-shop") that every step of the page follows. The texts are examples; every number derived from them
   (chunk sizes, hashes, BM25, cosine, fusion) is computed by engine.js with the product's own formulas and constants. */
const Demo = (() => {
  const E = typeof Engine !== "undefined" ? Engine : require("./engine.js");

  /* ---- the files of the scan (step 1) ---- */
  const files = [
    { path: "docs/refunds.md", size: 2840, state: "changed" },
    { path: "docs/shipping.md", size: 1310, state: "unchanged" },
    { path: "src/Orders/OrderService.cs", size: 1920, state: "changed" },
    { path: "src/Orders/OrderCancellation.cs", size: 1460, state: "unchanged" },
    { path: "tests/Orders/OrderServiceTests.cs", size: 2250, state: "unchanged" },
    { path: "docs/invoices.md", size: 980, state: "new" },
    { path: "docs/legacy-faq.md", size: 760, state: "deleted" }
  ];
  files.forEach((f, i) => { f.fp = E.sha256Hex("analyzer:v3|" + f.path).slice(0, 8); f.token = E.sha256Hex("token|" + f.path + "|" + f.size).slice(0, 8); f.newToken = f.state === "changed" ? E.sha256Hex("token2|" + f.path).slice(0, 8) : f.token; });

  /* ---- the C# file of the parse step (step 2) ---- */
  const csharp = [
    "namespace Acme.Orders;",
    "",
    "public class OrderService(Repo repo, PaymentGateway pay)",
    "{",
    "  public async Task RefundOrder(OrderId id)",
    "  {",
    "    var order = await repo.Get(id);",
    "    order.Refund();",
    "    await pay.ReturnPayment(order.PaymentId);",
    "  }",
    "}"
  ];


  /* ---- the Markdown file of the chunking step (step 3), built from real text lines ---- */
  const words = "the refund request is checked by support before the payment is sent back to the original method of the customer and the order status changes".split(" ");
  function line(len, seed) { let s = "", i = seed; while (s.length < len - 8) { s += (s ? " " : "") + words[i % words.length]; i += 3; } return s + "."; }
  function para(n, len, seed) { return Array.from({ length: n }, (_, i) => line(len + ((i * 7 + seed) % 9) - 4, seed + i * 5)); }
  const md = []; const secs = [];
  const push = (arr) => { const s = md.length + 1; md.push(...arr); return [s, md.length]; };
  let r;
  r = push(["# Orders", "", ...para(3, 66, 1), ""]); secs.push({ kind: "text", s: r[0], e: r[1] - 1, path: "Orders", newChunk: true });
  r = push(["## Refund flow", ""]); const h2s = r[0];
  r = push(para(7, 70, 2)); const t1 = r;
  push([""]);
  r = push(["```csharp", "await orders.Refund(id);", "await payments.Return(order.PaymentId);", "await notifier.Send(order.CustomerId);", "// the refund is audited", "```"]); const code = r;
  push([""]);
  r = push(para(5, 68, 4)); const t2 = r;
  push([""]);
  secs.push({ kind: "text", s: h2s, e: t1[1], path: "Orders > Refund flow", newChunk: true });
  secs.push({ kind: "code", s: code[0], e: code[1], path: "Orders > Refund flow", atomic: true });
  secs.push({ kind: "text", s: t2[0], e: t2[1], path: "Orders > Refund flow" });
  r = push(["### Edge cases", ""]); const h3s = r[0];
  r = push(para(4, 66, 6)); secs.push({ kind: "text", s: h3s, e: r[1], path: "Orders > Refund flow > Edge cases" });
  push([""]);
  r = push(["## Shipping", ""]); const h2b = r[0];
  r = push(para(6, 70, 3)); secs.push({ kind: "text", s: h2b, e: r[1], path: "Orders > Shipping", newChunk: true });
  push([""]);
  r = push(["## History", ""]); const h2c = r[0];
  r = push([...para(13, 76, 5), "", ...para(13, 74, 8), "", ...para(12, 78, 2)]); secs.push({ kind: "text", s: h2c, e: r[1], path: "Orders > History", newChunk: true });
  const mdChunks = E.buildChunks(md, secs.map((x) => ({ s: x.s, e: x.e, path: x.path, atomic: !!x.atomic, newChunk: !!x.newChunk })));

  /* ---- the search corpus (steps 4-11): six chunks of the project ---- */
  const chunks = [
    { id: "c1", path: "docs/refunds.md", lines: [12, 19], heading: "Refunds", title: "Refunds", test: false,
      text: "A refund returns the money of an order to the customer. Support approves the refund request, then the amount goes back to the original method." },
    { id: "c2", path: "src/Orders/OrderService.cs", lines: [3, 11], heading: "Acme.Orders.OrderService", title: "OrderService", test: false,
      text: "public class OrderService(IOrderRepository repo, PaymentGateway payments) { public async Task RefundOrder(OrderId id) { var order = await repo.Get(id); order.Refund(); await payments.ReturnPayment(order.PaymentId); } }" },
    { id: "c3", path: "src/Orders/OrderCancellation.cs", lines: [5, 17], heading: "Acme.Orders.OrderCancellation", title: "OrderCancellation", test: false,
      text: "public async Task CancelOrder(OrderId id) { var order = await repo.Get(id); order.Cancel(); await notifier.Send(order.CustomerId); }" },
    { id: "c4", path: "docs/shipping.md", lines: [1, 14], heading: "Shipping", title: "Shipping", test: false,
      text: "Orders ship within two business days. The carrier sends a tracking number to the customer by e-mail." },
    { id: "c5", path: "tests/Orders/OrderServiceTests.cs", lines: [8, 22], heading: "Acme.Orders.OrderServiceTests", title: "OrderServiceTests", test: true,
      text: "public async Task RefundOrder_ReturnsPayment() { await service.RefundOrder(id); Assert.True(payments.ReturnedPayment(id)); }" },
    { id: "c6", path: "docs/invoices.md", lines: [1, 11], heading: "Invoices", title: "Invoices", test: false,
      text: "An invoice lists the order lines, the tax and the amount received for the order." }
  ];
  chunks.forEach((c) => {
    c.embedText = E.composeEmbeddingText(c.title, c.heading, c.text);
    c.hash = E.sha256Hex(c.embedText);
    /* the path is added to the first chunk of a document only (DocumentBuilder.CreateChunk, ordinal 0) */
    c.search = E.searchText(c.title, c.heading, c.text, c.lines[0] <= 3 ? c.path : null);
    c.tokens = E.ftsTokens(c.search);
  });

  const query = "RefundOrder payment";
  const queryTerms = E.queryTerms(query);
  const kw = E.bm25(chunks.map((c) => c.tokens), queryTerms);
  const kwOrder = kw.rows.filter((x) => x.score > 0).sort((a, b) => b.score - a.score || a.i - b.i).map((x) => chunks[x.i].id);

  /* illustrative 2-D projection: unit vectors (a real 384-d vector has 384 components, this shows two). Angles in degrees. */
  const angle = { q: 33, c1: 44, c2: 56, c3: 90, c4: 168, c5: 19, c6: 128 };
  const unit = (deg) => [Math.cos((deg * Math.PI) / 180), Math.sin((deg * Math.PI) / 180)];
  const vec = Object.fromEntries(Object.entries(angle).map(([k, a]) => [k, unit(a)]));
  const sim = Object.fromEntries(chunks.map((c) => [c.id, E.dot(vec.q, vec[c.id])]));
  const vecOrder = chunks.map((c) => c.id).sort((a, b) => sim[b] - sim[a]);

  const fused = E.fuse([kwOrder, vecOrder]);
  const fusedOrder = [...fused.keys()].sort((a, b) => fused.get(b) - fused.get(a) || a.localeCompare(b));
  /* entities for the entity-ranking part of step 11 (the term of the search is "refund") */
  const entities = [
    { name: "Refund", kind: "class", certainty: 0 },
    { name: "RefundOrder", kind: "method", certainty: 0 },
    { name: "RefundPolicy", kind: "class", certainty: 0 },
    { name: "Refunds", kind: "document", certainty: 0 },
    { name: "ProcessRefund", kind: "method", certainty: 0 }
  ];
  return { files, csharp, md, mdChunks, mdSecs: secs, chunks, query, queryTerms, kw, kwOrder, vec, angle, sim, vecOrder, fused, fusedOrder, entities };
})();
if (typeof module !== "undefined") module.exports = Demo;
