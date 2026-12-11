// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// Applies the theme before the first paint to avoid a flash. ContextIndex itself has one theme, the light one; every other theme is a
// plugin's (extension point ui-contributions, kind theme; for example the Dark Mode plugin). The host writes the plugin themes it
// offers now on <html> (App.razor): data-ci-themes="<id>=<base> ..." and data-ci-dark-theme="<id>" (the first one with a dark base: the
// theme that follows the operating system's dark preference). data-theme is "light", or the base of the plugin theme in effect;
// data-ci-theme is that plugin theme (its colour tokens in /plugin-themes.css). Stored in this browser: ci-theme (the base of the choice)
// and ci-theme-plugin (the plugin theme chosen). js/ci.js calls window.ciThemeResolve again (enhanced navigation, operating-system change).
(function () {
    var PLUGIN_THEME_ID = /^[a-z0-9][a-z0-9.\/-]{0,200}$/;

    function read(key) {
        try { return localStorage.getItem(key); } catch (e) { return null; /* storage unavailable */ }
    }

    function write(key, value) {
        try {
            if (value === null) localStorage.removeItem(key);
            else localStorage.setItem(key, value);
        } catch (e) { /* storage unavailable */ }
    }

    /** The plugin themes the host offers now: id -> base ("light" or "dark"). */
    function available(root) {
        var themes = {};
        (root.getAttribute("data-ci-themes") || "").split(" ").forEach(function (pair) {
            var at = pair.lastIndexOf("=");
            if (at <= 0) return;
            var id = pair.slice(0, at), base = pair.slice(at + 1);
            if (PLUGIN_THEME_ID.test(id) && (base === "light" || base === "dark")) themes[id] = base;
        });
        return themes;
    }

    function prefersDark() {
        return !!(window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches);
    }

    /**
     * Works out and applies the theme: the stored plugin theme while the host offers it; else, without an explicit choice, the dark plugin
     * theme when the operating system prefers dark; else the light theme. A stored plugin theme the host does not offer now (plugin
     * removed, hidden, licence or trial ended) stays stored, so it comes back with the plugin; the light theme shows meanwhile.
     * Migration: the built-in dark theme of earlier versions (ci-theme "dark" without a plugin theme) moves to the dark plugin theme when
     * the host offers one, else to the light theme with a one-time notice (ci-theme-notice "pending"; the theme switch shows it).
     */
    function resolve() {
        var root = document.documentElement;
        var themes = available(root);
        var dark = root.getAttribute("data-ci-dark-theme");
        if (!dark || themes[dark] !== "dark") dark = null;
        var base = read("ci-theme");
        var stored = read("ci-theme-plugin");
        if (stored !== null && !PLUGIN_THEME_ID.test(stored)) stored = null;
        if (stored === null && base === "dark") {
            if (dark) {
                stored = dark;
                write("ci-theme-plugin", dark);
                write("ci-theme-migrated", "plugin");
            } else {
                base = "light";
                write("ci-theme", "light");
                if (read("ci-theme-notice") === null) write("ci-theme-notice", "pending");
            }
        }
        var plugin = stored !== null && themes[stored] ? stored : null;
        var auto = false;
        if (plugin === null && stored === null && base !== "light" && dark && prefersDark()) {
            plugin = dark;
            auto = true;
        }
        var theme = plugin ? themes[plugin] : "light";
        root.setAttribute("data-theme", theme);
        if (plugin) root.setAttribute("data-ci-theme", plugin);
        else root.removeAttribute("data-ci-theme");
        if (auto) root.setAttribute("data-ci-theme-auto", "");
        else root.removeAttribute("data-ci-theme-auto");
        return { theme: theme, plugin: plugin, auto: auto, dark: dark, osDark: prefersDark() };
    }

    window.ciThemeResolve = resolve;
    resolve();
    // Reduced motion (css/motion.css): the reduced versions of the loading animations apply from the first paint (js/motion.js keeps it current).
    if (window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches) document.documentElement.classList.add("ci-rm");
})();
