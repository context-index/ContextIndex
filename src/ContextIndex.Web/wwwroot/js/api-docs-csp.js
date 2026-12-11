// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// The API reference (/api/docs, Scalar) inserts its style sheets with <style> elements created from script. The Content-Security-Policy
// allows inline style elements only with the response's nonce: Scalar's main style sheet reads it from <meta property="csp-nonce">,
// two smaller ones (toasts, layout) do not. This script, loaded before Scalar, gives every <style> element that a script creates the
// page's nonce. Style elements in markup (parser-inserted, innerHTML) still need the nonce and stay blocked.
(() => {
    const meta = document.querySelector('meta[property="csp-nonce"]');
    const nonce = meta && meta.content;
    if (!nonce) return;
    const create = Document.prototype.createElement;
    Document.prototype.createElement = function (name, options) {
        const element = create.call(this, name, options);
        if (typeof name === "string" && name.toLowerCase() === "style") element.nonce = nonce;
        return element;
    };
})();
