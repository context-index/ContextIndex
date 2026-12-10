// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// Motion helpers for css/motion.css (docs/design-system.md#motion), no dependencies:
// - html.ci-rm follows prefers-reduced-motion (theme-init.js sets it before the first paint; this keeps it current when it changes);
// - html.ci-tab-hidden while the tab is hidden, and data-offscreen on .ci-motion roots outside the viewport: their CSS animations pause
//   (motion.css) and their SMIL timelines (Orbit, SparkMorph) are paused, so nothing animates where nobody can see it.
(function () {
    "use strict";
    var root = document.documentElement;

    if (window.matchMedia) {
        var reduced = window.matchMedia("(prefers-reduced-motion: reduce)");
        var applyReduced = function () { root.classList.toggle("ci-rm", reduced.matches); };
        applyReduced();
        if (reduced.addEventListener) reduced.addEventListener("change", applyReduced);
    }

    function setSmil(element, paused) {
        var svgs = element.tagName && element.tagName.toLowerCase() === "svg" ? [element] : element.querySelectorAll("svg");
        for (var i = 0; i < svgs.length; i++) {
            var svg = svgs[i];
            if (typeof svg.pauseAnimations !== "function" || !svg.querySelector("animate, animateMotion")) continue;
            if (paused) svg.pauseAnimations();
            else svg.unpauseAnimations();
        }
    }

    function applyHidden() {
        root.classList.toggle("ci-tab-hidden", document.hidden);
        var all = document.querySelectorAll(".ci-motion");
        for (var i = 0; i < all.length; i++) setSmil(all[i], document.hidden || all[i].hasAttribute("data-offscreen"));
    }
    document.addEventListener("visibilitychange", applyHidden);

    // A form of the static account pages that posts (sign-in, two-factor, recovery, setup): its submit button turns busy (A2 Frame sweep
    // from the page's <template id="ci-busy-mark">, aria-busy) until the next page arrives; restored when the page comes back from the cache.
    // An enhanced form (data-enhance, the setup) is submitted by Blazor, which prevents the browser's own submit: busy as well, until the
    // patched page replaces the button.
    document.addEventListener("submit", function (event) {
        var form = event.target;
        if (!form || !form.closest || !form.closest(".ci-auth-card")) return;
        var button = event.submitter;
        var enhanced = form.hasAttribute("data-enhance");
        setTimeout(function () {
            if ((event.defaultPrevented && !enhanced) || !button || !button.classList || !button.classList.contains("ci-btn") || button.getAttribute("aria-busy") === "true") return;
            button.setAttribute("aria-busy", "true");
            button.classList.add("ci-btn-loading");
            var template = document.getElementById("ci-busy-mark");
            if (!template || !template.content.firstElementChild) return;
            var mark = template.content.firstElementChild.cloneNode(true);
            var icon = button.querySelector(".ci-icon");
            button.__ciIcon = icon;
            if (icon) icon.replaceWith(mark);
            else button.insertBefore(mark, button.firstChild);
            button.__ciMark = mark;
        }, 0);
    });
    window.addEventListener("pageshow", function (event) {
        if (!event.persisted) return;
        var busy = document.querySelectorAll(".ci-auth-card .ci-btn[aria-busy=true]");
        for (var i = 0; i < busy.length; i++) {
            var button = busy[i];
            button.removeAttribute("aria-busy");
            button.classList.remove("ci-btn-loading");
            if (button.__ciMark) {
                if (button.__ciIcon) button.__ciMark.replaceWith(button.__ciIcon);
                else button.__ciMark.remove();
            }
        }
    });

    if (!("IntersectionObserver" in window) || !("MutationObserver" in window)) return;

    var observer = new IntersectionObserver(function (entries) {
        for (var i = 0; i < entries.length; i++) {
            var entry = entries[i];
            var element = entry.target;
            var off = !entry.isIntersecting;
            if (off === element.hasAttribute("data-offscreen")) continue;
            if (off) element.setAttribute("data-offscreen", "");
            else element.removeAttribute("data-offscreen");
            setSmil(element, off || document.hidden);
        }
    }, { rootMargin: "64px" });

    function each(node, action) {
        if (node.nodeType !== 1) return;
        if (node.classList.contains("ci-motion")) action(node);
        var inner = node.getElementsByClassName("ci-motion");
        for (var i = 0; i < inner.length; i++) action(inner[i]);
    }
    function watch(element) { observer.observe(element); }
    function unwatch(element) { observer.unobserve(element); }

    function start() {
        each(document.body, watch);
        new MutationObserver(function (records) {
            for (var i = 0; i < records.length; i++) {
                var record = records[i];
                // A component that becomes animated in place (AuraBorder switched on) gets its class later.
                if (record.type === "attributes") {
                    if (record.target.classList && record.target.classList.contains("ci-motion")) watch(record.target);
                    continue;
                }
                for (var a = 0; a < record.addedNodes.length; a++) each(record.addedNodes[a], watch);
                for (var r = 0; r < record.removedNodes.length; r++) each(record.removedNodes[r], unwatch);
            }
        }).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ["class"] });
    }

    if (document.body) start();
    else document.addEventListener("DOMContentLoaded", start);
})();
