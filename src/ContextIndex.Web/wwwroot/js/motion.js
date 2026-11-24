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
