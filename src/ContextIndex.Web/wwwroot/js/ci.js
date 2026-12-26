// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// ContextIndex UI helpers (ES module, no dependencies, works offline):
// clipboard copy, <dialog> showModal/close, theme persistence, keyboard shortcuts (Ctrl/Cmd+K and "/") and the language picker.
// Exposed as window.ci for Blazor JS interop (e.g. JS.InvokeAsync<bool>("ci.copyText", text)).

const THEME_KEY = "ci-theme";
// A plugin's theme (extension point ui-contributions): the value of data-ci-theme, its colour tokens over the light theme's.
const PLUGIN_THEME_KEY = "ci-theme-plugin";
const PLUGIN_THEME_ID = /^[a-z0-9][a-z0-9.\/-]{0,200}$/;
// One-time notice: the built-in dark theme of earlier versions is the Dark Mode plugin now (js/theme-init.js sets it).
const NOTICE_KEY = "ci-theme-notice";
const MIGRATED_KEY = "ci-theme-migrated";

function store(key, value) {
    try {
        if (value === null) localStorage.removeItem(key);
        else localStorage.setItem(key, value);
    } catch { /* storage unavailable */ }
}

function stored(key) {
    try {
        return localStorage.getItem(key);
    } catch {
        return null;
    }
}

/** Works out and applies the theme again (js/theme-init.js); returns { theme, plugin, auto, dark, osDark }. */
function resolveTheme() {
    if (typeof window.ciThemeResolve === "function") return window.ciThemeResolve();
    document.documentElement.setAttribute("data-theme", "light");
    return { theme: "light", plugin: null, auto: false, dark: null, osDark: false };
}

/** The dark plugin theme the host offers (data-ci-dark-theme), or null. */
function darkTheme() {
    return document.documentElement.getAttribute("data-ci-dark-theme") || null;
}

const theme = {
    /** The base of the theme in effect: "light", or "dark" while a plugin theme with a dark base applies. */
    get() {
        return document.documentElement.getAttribute("data-theme") || "light";
    },
    /**
     * Applies and stores an explicit choice: "light" is ContextIndex's own theme. "dark" is the dark plugin theme when the host offers one
     * (Dark Mode plugin); without one the light theme applies (ContextIndex has no dark theme of its own). Returns the theme in effect.
     */
    set(value) {
        if (value === "dark" && darkTheme()) return theme.setPlugin(darkTheme(), "dark") ? "dark" : theme.get();
        store(THEME_KEY, "light");
        store(PLUGIN_THEME_KEY, null);
        return resolveTheme().theme;
    },
    /** The plugin theme in effect (the data-ci-theme value) or null. */
    plugin() {
        return document.documentElement.getAttribute("data-ci-theme") || null;
    },
    /** Applies and stores a plugin's theme with its base ("light" or "dark"); null id: back to the light theme. Returns the plugin theme in effect. */
    setPlugin(id, base) {
        if (id !== null && !PLUGIN_THEME_ID.test(id || "")) return theme.plugin();
        if (id === null) {
            store(THEME_KEY, "light");
            store(PLUGIN_THEME_KEY, null);
        } else {
            store(THEME_KEY, base === "dark" ? "dark" : "light");
            store(PLUGIN_THEME_KEY, id);
        }
        return resolveTheme().plugin;
    },
    /**
     * The plugin themes the host offers now, while the page is open (the theme switch reads them again when a plugin is activated or
     * selected, and when its menu opens): writes what App.razor writes on a page load - data-ci-themes ("<id>=<base>" pairs, null: none),
     * data-ci-dark-theme (null: none), the meta colour scheme and the link to the themes' style sheet (href with its version tag, null:
     * none) - and applies the theme again (a stored choice of a theme that is offered again comes back). Returns the theme in effect.
     */
    offer(list, dark, href) {
        const root = document.documentElement;
        if (list) root.setAttribute("data-ci-themes", list);
        else root.removeAttribute("data-ci-themes");
        if (dark) root.setAttribute("data-ci-dark-theme", dark);
        else root.removeAttribute("data-ci-dark-theme");
        const scheme = document.querySelector('meta[name="color-scheme"]');
        if (scheme) scheme.setAttribute("content", dark ? "light dark" : "light");
        let link = document.querySelector("link[data-ci-plugin-themes]");
        if (href && /^plugin-themes\.css(\?v=[A-Za-z0-9]+)?$/.test(href)) {
            if (!link) {
                link = document.createElement("link");
                link.rel = "stylesheet";
                link.setAttribute("data-ci-plugin-themes", "");
                document.head.appendChild(link);
            }
            if (link.getAttribute("href") !== href) link.setAttribute("href", href);
        } else if (!href && link) {
            link.remove();
        }
        return resolveTheme().theme;
    },
    /** The sign-in pages' button: the light theme and the dark plugin theme (when there is one) in turn. */
    toggle() {
        return theme.set(theme.get() === "dark" ? "light" : "dark");
    },
    /** What applies and why, for the usage meters: { theme, plugin, auto (follows the system), dark (the dark plugin theme), osDark }. */
    state() {
        const root = document.documentElement;
        return {
            theme: theme.get(), plugin: theme.plugin(), auto: root.hasAttribute("data-ci-theme-auto"), dark: darkTheme(),
            osDark: !!(window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches),
        };
    },
    /**
     * The one-time notice of the migration: "dark-mode" once when the built-in dark theme of earlier versions fell back to the light theme
     * (then "shown"), "migrated" once when it moved to the dark plugin theme, else null.
     */
    takeNotice() {
        if (stored(NOTICE_KEY) === "pending") {
            store(NOTICE_KEY, "shown");
            return "dark-mode";
        }
        if (stored(MIGRATED_KEY) === "plugin") {
            store(MIGRATED_KEY, "counted");
            return "migrated";
        }
        return null;
    },
};

async function copyText(text) {
    try {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(text);
            return true;
        }
    } catch { /* fall back below */ }
    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "");
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();
    let ok = false;
    try { ok = document.execCommand("copy"); } catch { ok = false; }
    document.body.removeChild(area);
    return ok;
}

const dialog = {
    /** Opens a native dialog modally (focus moves inside; the rest of the page becomes inert). */
    open(element) {
        if (!element || element.open) return;
        element.__ciReturnFocus = document.activeElement;
        if (!element.__ciCancelGuard) {
            // Escape closes the dialog unless it is not dismissible (e.g. a secret that must be acknowledged).
            element.addEventListener("cancel", event => {
                if (element.dataset.dismissible === "false") event.preventDefault();
            });
            // Side sheets and dialogs with data-ci-light-dismiss (the notifications of the top bar, the Hugging Face searches) also close
            // on a click or tap on the scrim around them, like the other popups of the top bar (popup, below). Both the press and the
            // release must be on the scrim: a text selection dragged out of the sheet does not close it. The close event tells the
            // component (Components/UI/Drawer, Components/UI/Dialog).
            const onScrim = (event) => {
                if (event.target !== element) return false;
                const box = element.getBoundingClientRect();
                return event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom;
            };
            element.addEventListener("pointerdown", event => { element.__ciScrimPress = onScrim(event); });
            element.addEventListener("click", event => {
                const pressed = element.__ciScrimPress;
                element.__ciScrimPress = false;
                if (!pressed || !onScrim(event) || element.dataset.ciLightDismiss !== "true" || element.dataset.dismissible === "false") return;
                if (typeof element.close === "function") element.close();
            });
            element.__ciCancelGuard = true;
        }
        if (typeof element.showModal === "function") element.showModal();
        else element.setAttribute("open", "");
        const autofocus = element.querySelector("[autofocus]") || element.querySelector("[data-dialog-initial]");
        if (autofocus && typeof autofocus.focus === "function") autofocus.focus();
    },
    close(element) {
        if (!element) return;
        if (element.open && typeof element.close === "function") element.close();
        else element.removeAttribute("open");
        const target = element.__ciReturnFocus;
        element.__ciReturnFocus = null;
        if (target && document.contains(target) && typeof target.focus === "function") target.focus();
    },
};

function focusElement(element, select) {
    if (!element || typeof element.focus !== "function") return false;
    element.focus();
    if (select && typeof element.select === "function") element.select();
    return true;
}

/**
 * Deep links to a row (PluginStoreLinks: an installed plugin's row, an extension point): waits until the page has rendered the element
 * (pages load their data after the navigation), scrolls it to the middle, moves the focus there and highlights it for a moment
 * (ci-reveal-flash; no animation with reduced motion). Gives up after the timeout. Returns at once.
 */
function reveal(id, timeoutMs = 10000, current = null) {
    if (!id) return false;
    const started = Date.now();
    const attempt = () => {
        if (current && !current()) return;
        const element = document.getElementById(id);
        if (!element) {
            if (Date.now() - started < timeoutMs) setTimeout(attempt, 100);
            return;
        }
        setTimeout(() => {
            if (current && !current()) return;
            const reduce = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
            element.scrollIntoView({ block: "center", behavior: reduce ? "auto" : "smooth" });
            if (!isFocusable(element)) element.setAttribute("tabindex", "-1");
            element.focus({ preventScroll: true });
            element.classList.remove("ci-reveal-flash");
            void element.offsetWidth;
            element.classList.add("ci-reveal-flash");
            setTimeout(() => element.classList.remove("ci-reveal-flash"), 2600);
        }, 80);
    };
    attempt();
    return true;
}

function scrollToId(id) {
    const element = document.getElementById(id);
    if (!element) return false;
    element.scrollIntoView({ block: "center" });
    return true;
}

// Validation summaries (Components/UI/ErrorSummary.razor): move to an invalid field. The target is the control itself
// or a container (a section, a fieldset); a container focuses its first invalid, else its first enabled control.
const FOCUSABLE = "input:not([type=hidden]):not([disabled]), select:not([disabled]), textarea:not([disabled]), button:not([disabled]), [tabindex]:not([tabindex='-1'])";

function focusTarget(element) {
    if (!element) return null;
    if (element.matches(FOCUSABLE) || element.getAttribute("tabindex") === "-1") return element;
    return element.querySelector("[aria-invalid='true']") || element.querySelector(FOCUSABLE);
}

// The last control that had the focus outside a settings save bar: the focus goes back to it when the bar leaves the page.
let lastOutsideSaveBar = null;
document.addEventListener("focusin", (event) => {
    if (event.target instanceof HTMLElement && !event.target.closest(".ci-savebar")) lastOutsideSaveBar = event.target;
});

const form = {
    /** After a save bar left the page with the focus on it: back to the control used before it, else the main content. */
    restoreFocus() {
        if (document.activeElement && document.activeElement !== document.body) return;
        const previous = lastOutsideSaveBar;
        const target = previous?.isConnected && previous.getClientRects().length > 0 && !previous.disabled ? previous : document.getElementById("ci-main");
        target?.focus({ preventScroll: true });
    },
    /** Scrolls a field (by id) into view and focuses it; false when it is not on the page. */
    focusField(id) {
        const element = id ? document.getElementById(id) : null;
        const panel = element?.closest("[data-page-tab][hidden]");
        if (panel) {
            document.getElementById(panel.getAttribute("aria-labelledby"))?.click();
            const observer = new MutationObserver(() => {
                if (!panel.hidden) {
                    observer.disconnect();
                    form.focusField(id);
                }
            });
            observer.observe(panel, { attributes: true, attributeFilter: ["hidden"] });
            setTimeout(() => observer.disconnect(), 5000);
            return true;
        }
        const target = focusTarget(element);
        if (!target) return false;
        const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
        (element.closest("[data-ci-field]") || target).scrollIntoView({ block: "center", behavior: reduce ? "auto" : "smooth" });
        target.focus({ preventScroll: true });
        return true;
    },
    /** Focuses the first field marked aria-invalid inside a container (by id; the document when it is missing). */
    focusFirstInvalid(containerId) {
        const scope = (containerId && document.getElementById(containerId)) || document;
        const target = scope.querySelector("[aria-invalid='true']");
        if (!target || !target.id) return target ? (target.focus(), true) : false;
        return form.focusField(target.id);
    },
};

/** Downloads text content as a file (used for exports that are generated in the circuit). */
function downloadText(fileName, mime, content) {
    const blob = new Blob([content], { type: mime || "text/plain" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Starts the download of a same-origin link (a plugin's file: the server answers with Content-Disposition: attachment). */
function downloadUrl(url, fileName) {
    let target;
    try { target = new URL(url, document.baseURI); } catch { return false; }
    if (target.origin !== window.location.origin) return false;
    const link = document.createElement("a");
    link.href = target.href;
    link.download = fileName || "";
    link.rel = "noopener";
    document.body.appendChild(link);
    link.click();
    link.remove();
    return true;
}

function isTyping(target) {
    if (!target) return false;
    const tag = target.tagName;
    return target.isContentEditable || tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT";
}

/**
 * Ctrl/Cmd+K anywhere opens the global search of the top bar; "/" outside text fields focuses the page's own search field
 * (search page, explorer) when it has one, else the global search. Without the global search (static pages) the search page opens.
 */
function onKeyDown(event) {
    const commandK = (event.ctrlKey || event.metaKey) && !event.altKey && (event.key === "k" || event.key === "K");
    const slash = event.key === "/" && !event.ctrlKey && !event.metaKey && !event.altKey && !isTyping(event.target);
    if (!commandK && !slash) return;
    if (document.querySelector("dialog[open]")) return;
    const field = document.querySelector("[data-ci-search-target]");
    if (slash && field) {
        event.preventDefault();
        focusElement(field, true);
        return;
    }
    const input = document.querySelector("[data-ci-gs-input]");
    if (input) {
        event.preventDefault();
        palette.activate(input);
        return;
    }
    if (field) {
        event.preventDefault();
        focusElement(field, true);
        return;
    }
    const trigger = document.querySelector("[data-ci-command-search]");
    if (trigger) {
        event.preventDefault();
        trigger.click();
    }
}

document.addEventListener("keydown", onKeyDown);

// Roving focus inside [data-ci-roving] groups (segmented controls, tab lists, menus): arrow keys, Home and End move the
// focus between [data-ci-roving-item] elements; unless data-ci-roving-select="false" the focused item is also activated
// (selection follows focus, as with native radio buttons).
document.addEventListener("keydown", (event) => {
    const group = event.target && event.target.closest ? event.target.closest("[data-ci-roving]") : null;
    if (!group || event.altKey || event.ctrlKey || event.metaKey) return;
    const orientation = group.getAttribute("data-ci-roving");
    // Right-to-left pages (Arabic): ArrowLeft moves to the next item, as the items are laid out from the right.
    const forward = getComputedStyle(group).direction === "rtl" ? -1 : 1;
    const horizontal = { ArrowRight: forward, ArrowLeft: -forward };
    const vertical = { ArrowDown: 1, ArrowUp: -1 };
    let step = null;
    if (event.key in horizontal && orientation !== "vertical") step = horizontal[event.key];
    else if (event.key in vertical && orientation !== "horizontal") step = vertical[event.key];
    else if (event.key === "Home" || event.key === "End") step = event.key;
    if (step === null) return;
    const items = Array.from(group.querySelectorAll("[data-ci-roving-item]")).filter((el) => !el.disabled && el.closest("[data-ci-roving]") === group);
    if (items.length === 0) return;
    const index = items.indexOf(document.activeElement);
    let next;
    if (step === "Home") next = items[0];
    else if (step === "End") next = items[items.length - 1];
    else next = items[(index + step + items.length) % items.length];
    event.preventDefault();
    next.focus();
    if (group.getAttribute("data-ci-roving-select") !== "false" && typeof next.click === "function") next.click();
});

// Drag-to-pan inside [data-ci-pan] scroll containers (graph canvas); clicks on buttons and links are not affected.
document.addEventListener("pointerdown", (event) => {
    const pane = event.target && event.target.closest ? event.target.closest("[data-ci-pan]") : null;
    if (!pane || event.button !== 0 || event.target.closest("button, a, input, select, textarea")) return;
    const startX = event.clientX, startY = event.clientY, left = pane.scrollLeft, top = pane.scrollTop;
    pane.setPointerCapture(event.pointerId);
    pane.classList.add("ci-panning");
    const move = (e) => { pane.scrollLeft = left - (e.clientX - startX); pane.scrollTop = top - (e.clientY - startY); };
    const up = () => {
        pane.classList.remove("ci-panning");
        pane.removeEventListener("pointermove", move);
        pane.removeEventListener("pointerup", up);
        pane.removeEventListener("pointercancel", up);
    };
    pane.addEventListener("pointermove", move);
    pane.addEventListener("pointerup", up);
    pane.addEventListener("pointercancel", up);
});

// Language picker (<details data-ci-langpick>, also on static pages): ArrowDown/ArrowUp/Home/End move between the languages
// (ArrowDown on the closed button opens the list at the current language), Escape closes and returns to the button, and a
// click, tap or focus outside closes the list (popup, below). The languages are plain links (/culture/set), so the picker works without script.
function langItems(picker) {
    return Array.from(picker.querySelectorAll("[data-ci-langpick-item]"));
}

function closeLangPicker(picker, focusTrigger) {
    if (!picker.open) return;
    picker.open = false;
    if (focusTrigger) picker.querySelector("summary")?.focus();
}

document.addEventListener("keydown", (event) => {
    const picker = event.target && event.target.closest ? event.target.closest("[data-ci-langpick]") : null;
    if (!picker || event.altKey || event.ctrlKey || event.metaKey) return;
    const items = langItems(picker);
    if (items.length === 0) return;
    const onTrigger = event.target.tagName === "SUMMARY";
    if (event.key === "Escape") {
        if (!picker.open) return;
        event.preventDefault();
        closeLangPicker(picker, true);
        return;
    }
    if (!["ArrowDown", "ArrowUp", "Home", "End"].includes(event.key)) return;
    event.preventDefault();
    if (!picker.open) picker.open = true;
    const index = items.indexOf(document.activeElement);
    let next;
    if (event.key === "Home") next = items[0];
    else if (event.key === "End") next = items[items.length - 1];
    else if (onTrigger || index < 0) {
        const current = items.find((item) => item.getAttribute("aria-current") === "true");
        next = event.key === "ArrowUp" && !current ? items[items.length - 1] : current || items[0];
    } else next = items[(index + (event.key === "ArrowDown" ? 1 : -1) + items.length) % items.length];
    next.focus();
});

// A click or focus outside the picker and Escape outside it close the list: see the shared popup closing (popup, below).

// Switching the language keeps the current page: the link returns to the address the page has now (an interactive page may have changed it
// after the picker was rendered, e.g. a new chat that became /chat/{id}), and an unsent chat question survives the reload.
document.addEventListener("click", (event) => {
    const element = event.target instanceof Element ? event.target : null;
    const link = element?.closest("a[data-ci-langpick-item]");
    if (!link) return;
    try {
        const url = new URL(link.href, location.href);
        url.searchParams.set("returnUrl", location.pathname + location.search + location.hash);
        link.href = url.pathname + url.search;
    } catch { /* keep the rendered link */ }
    const draft = document.getElementById("chat-question");
    try {
        if (draft instanceof HTMLTextAreaElement && draft.value.trim().length > 0) sessionStorage.setItem("ci-chat-draft", JSON.stringify({ path: location.pathname, text: draft.value }));
    } catch { /* storage unavailable */ }
}, true);

/** Size of an element (for "fit to view"). */
function measure(element) {
    if (!element) return { width: 0, height: 0 };
    return { width: element.clientWidth, height: element.clientHeight };
}

// Copy buttons of static pages (CodeBlock with StaticCopy, e.g. the pgvector guide of the first-run setup): copy the text of the
// element named by data-ci-copy-from and confirm it on the button for a moment.
document.addEventListener("click", async (event) => {
    const element = event.target instanceof Element ? event.target : null;
    const button = element?.closest("[data-ci-copy-from]");
    if (!button) return;
    const source = document.getElementById(button.getAttribute("data-ci-copy-from") || "");
    if (!source) return;
    const ok = await copyText(source.textContent || "");
    if (!ok) return;
    const label = button.textContent;
    button.textContent = button.getAttribute("data-copied") || label;
    setTimeout(() => { button.textContent = label; }, 1600);
});

// Recovery codes (RecoveryCodeList, static pages and the profile): copy or download the text file of the set, or print only the set.
// Document-level handlers, so they work without a circuit; the status element of the set announces the result politely.
function printElement(element) {
    if (!element) return;
    const root = document.documentElement;
    element.classList.add("ci-print-target");
    root.classList.add("ci-printing");
    const done = () => {
        element.classList.remove("ci-print-target");
        root.classList.remove("ci-printing");
        window.removeEventListener("afterprint", done);
    };
    window.addEventListener("afterprint", done);
    window.print();
    // Browsers without afterprint (or with a non-blocking print dialog) restore after a moment.
    setTimeout(done, 60000);
}

document.addEventListener("click", async (event) => {
    const element = event.target instanceof Element ? event.target : null;
    const button = element?.closest("[data-ci-recovery-copy], [data-ci-recovery-download], [data-ci-recovery-print]");
    if (!button) return;
    const set = button.closest(".ci-recovery");
    const status = set?.querySelector("[data-ci-recovery-status]");
    const say = (text) => { if (status && text) { status.textContent = ""; setTimeout(() => { status.textContent = text; }, 50); } };
    if (button.hasAttribute("data-ci-recovery-print")) {
        printElement(document.getElementById(button.getAttribute("data-ci-recovery-print") || ""));
        return;
    }
    const source = document.getElementById(button.getAttribute("data-ci-recovery-copy") || button.getAttribute("data-ci-recovery-download") || "");
    if (!source) return;
    if (button.hasAttribute("data-ci-recovery-copy")) {
        if (await copyText(source.textContent || "")) say(status?.getAttribute("data-copied"));
        return;
    }
    downloadText(button.getAttribute("data-ci-file-name") || "contextindex-recovery-codes.txt", "text/plain;charset=utf-8", source.textContent || "");
    say(status?.getAttribute("data-downloaded"));
});

// Theme switch of static pages (no circuit).
document.addEventListener("click", (event) => {
    const toggle = event.target && event.target.closest ? event.target.closest("[data-ci-theme-toggle]") : null;
    if (toggle) theme.toggle();
});

// In-page links: "#id", or this page's own path with "#id". The document base is "/" (<base href="/">), so the browser — and
// Blazor's link interception — resolve a bare "#cpu" to "/#cpu" and navigate to the home page. Such links are handled here:
// the target scrolls into view (stays clear of the sticky top bar through scroll-padding), the fragment is recorded in the
// history like a normal fragment navigation, and the keyboard focus moves to the target (a focusable target such as the
// main landmark of the skip link) or to its heading (sections), so keyboard and screen-reader users continue there.
// Registered on <html> in the bubbling phase: after capture handlers that take over special links (chat citations) and
// before Blazor's handler on the document, which ignores clicks whose default action was prevented.
function fragmentOf(link) {
    const raw = link.getAttribute("href");
    if (raw === null) return null;
    let fragment;
    if (raw.startsWith("#")) fragment = raw.slice(1);
    else {
        let url;
        try { url = new URL(link.href, location.href); } catch { return null; }
        if (url.origin !== location.origin || url.pathname !== location.pathname || url.search !== location.search || url.hash === "") return null;
        fragment = url.hash.slice(1);
    }
    try { return decodeURIComponent(fragment); } catch { return fragment; }
}

function isFocusable(element) {
    return element.hasAttribute("tabindex") || element.matches("a[href], button, input, select, textarea, summary, [contenteditable='true']");
}

/** Scrolls to the element with the id, records "#id" in the history and moves the focus there; false when it does not exist. */
function goToFragment(id, pushHistory = true) {
    const reduce = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    const target = id ? document.getElementById(id) : null;
    if (pushHistory) {
        const url = location.pathname + location.search + (id ? "#" + encodeURIComponent(id) : "");
        // State null, as Blazor records same-page fragment navigations (its popstate handler then keeps the page).
        if (url !== location.pathname + location.search + location.hash) history.pushState(null, "", url);
    }
    if (!target) {
        if (!id) window.scrollTo({ top: 0, behavior: reduce ? "auto" : "smooth" });
        return false;
    }
    const heading = isFocusable(target) ? null : (target.matches("h1, h2, h3, h4, h5, h6") ? target : target.querySelector("h1, h2, h3, h4, h5, h6"));
    const focusTarget = heading ?? target;
    if (!isFocusable(focusTarget)) focusTarget.setAttribute("tabindex", "-1");
    target.scrollIntoView({ block: "start", behavior: reduce ? "auto" : "smooth" });
    focusTarget.focus({ preventScroll: true });
    return true;
}

document.documentElement.addEventListener("click", (event) => {
    if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    const link = event.target instanceof Element ? event.target.closest("a[href]") : null;
    if (!link || (link.target && link.target !== "_self") || link.hasAttribute("download")) return;
    const id = fragmentOf(link);
    if (id === null) return;
    const target = id && document.getElementById(id);
    if (id && (!target || target.closest("[data-page-tab][hidden]")) && document.querySelector("[data-ci-page-tabs]") && window.Blazor) {
        event.preventDefault();
        window.Blazor.navigateTo(location.pathname + location.search + "#" + encodeURIComponent(id));
        return;
    }
    event.preventDefault();
    goToFragment(id);
});

// Follow operating-system changes until the user picks a theme explicitly (the dark plugin theme, when the host offers one).
if (window.matchMedia) {
    window.matchMedia("(prefers-color-scheme: dark)").addEventListener("change", () => resolveTheme());
}

// Times in the reader's time zone: <time datetime="<UTC>" data-ci-local-time> (the server renders its own time with the zone spelled
// out as the fallback; a server in a container usually runs on UTC, so its bare time looks an hour or more off to the reader).
function localTimes() {
    const lang = document.documentElement.lang || undefined;
    document.querySelectorAll("time[data-ci-local-time]").forEach(element => {
        const at = new Date(element.getAttribute("datetime"));
        if (Number.isNaN(at.getTime())) return;
        element.textContent = at.toLocaleTimeString(lang, { hour: "2-digit", minute: "2-digit" });
        element.title = at.toLocaleString(lang, { dateStyle: "medium", timeStyle: "short" });
    });
}
if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", localTimes);
else localTimes();

// Static pages that post with enhanced form handling (the first-run setup): the page is patched, not reloaded. The element marked
// [data-ci-focus-on-load] (the error summary of a refused post, the result of a test) receives the focus and scrolls into view; after an
// enhanced navigation without one, the heading marked [data-ci-focus-after-navigation] (the new step) does, so screen readers announce it.
function focusOnLoad(afterNavigation) {
    const target = document.querySelector("[data-ci-focus-on-load]")
        ?? (afterNavigation ? document.querySelector("[data-ci-focus-after-navigation]") : null);
    if (!target) return;
    if (!isFocusable(target)) target.setAttribute("tabindex", "-1");
    const reduce = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    target.focus({ preventScroll: true });
    target.scrollIntoView({ block: "center", behavior: reduce ? "auto" : "smooth" });
}

// The setup's restart with the chosen database: wait until the new host answers (another boot id), then continue with the next step.
function setupRestart() {
    const element = document.querySelector("[data-ci-setup-restarting]");
    if (!element || element.ciPolling) return;
    element.ciPolling = true;
    const boot = element.getAttribute("data-ci-setup-restarting");
    const next = element.getAttribute("data-ci-continue") || "/account/setup";
    const poll = async () => {
        try {
            const response = await fetch("/account/setup/status", { cache: "no-store" });
            if (response.ok && (await response.json()).boot !== boot) { location.href = next; return; }
        } catch { /* the host is restarting */ }
        setTimeout(poll, 1000);
    };
    setTimeout(poll, 1500);
}

// The setup's ContextIndex Cloud step while the approval is pending: the check form is submitted at the cloud's interval (enhanced form
// handling, no page load) until the step shows another state. Hidden tabs wait.
function setupSubmitEvery() {
    const form = document.querySelector("form[data-ci-submit-every]");
    if (!form || form.ciTimer) return;
    const seconds = Math.min(60, Math.max(1, Number(form.getAttribute("data-ci-submit-every")) || 5));
    form.ciTimer = setTimeout(() => {
        form.ciTimer = 0;
        if (!form.isConnected || !form.hasAttribute("data-ci-submit-every")) return;
        if (document.hidden) setupSubmitEvery();
        else form.requestSubmit();
    }, seconds * 1000 + 500);
}

// The setup's PostgreSQL host: inside a container localhost is the container itself. The hint (rendered when ContextIndex runs in a
// container) shows while the field holds localhost or a loopback address, before the connection is tested.
function isLoopbackHost(value) {
    const host = (value || "").trim().replace(/\.$/, "").toLowerCase().replace(/^\[/, "").replace(/\]$/, "");
    return host === "localhost" || host.endsWith(".localhost") || /^127\.\d{1,3}\.\d{1,3}\.\d{1,3}$/.test(host)
        || host === "::1" || host === "0:0:0:0:0:0:0:1";
}
document.addEventListener("input", (event) => {
    const input = event.target;
    if (!(input instanceof HTMLInputElement) || !input.hasAttribute("data-ci-loopback-hint")) return;
    const loopback = isLoopbackHost(input.value);
    const hint = document.getElementById(input.getAttribute("data-ci-loopback-hint"));
    if (hint) hint.hidden = !loopback;
    // The notes on the right host inside a container open (they are never closed for the reader).
    if (loopback) document.querySelectorAll("details[data-ci-loopback-open]").forEach(note => { note.open = true; });
});

function staticPageLoaded() {
    focusOnLoad(false);
    setupRestart();
    setupSubmitEvery();
}
if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", staticPageLoaded);
else staticPageLoaded();

// Enhanced navigation of static pages may replace the <html> attributes: re-apply the theme.
function reapplyTheme() {
    resolveTheme();
    localTimes();
    focusOnLoad(true);
    setupRestart();
    setupSubmitEvery();
}
if (window.Blazor && typeof window.Blazor.addEventListener === "function") {
    window.Blazor.addEventListener("enhancedload", reapplyTheme);
} else {
    document.addEventListener("DOMContentLoaded", () => {
        if (window.Blazor && typeof window.Blazor.addEventListener === "function") window.Blazor.addEventListener("enhancedload", reapplyTheme);
    });
}

// Page visibility for polling views (resource indicator, monitors): the circuit pauses its timers while the tab is hidden.
const visibility = {
    target: null,
    bound: false,
    /** Reports changes of document.hidden to a .NET object (method SetHidden); returns the current state. */
    watch(reference) {
        visibility.target = reference;
        if (!visibility.bound) {
            document.addEventListener("visibilitychange", () => {
                const target = visibility.target;
                if (target) target.invokeMethodAsync("SetHidden", document.hidden).catch(() => { /* circuit gone */ });
            });
            visibility.bound = true;
        }
        return document.hidden;
    },
    unwatch() {
        visibility.target = null;
    },
};

// AI chat: Enter sends (Shift+Enter: new line), the composer grows with its text, the log follows new output while the reader is at its end,
// code blocks of answers have copy buttons and citation links open the sources side sheet (through the registered component). All handlers
// are delegated on the document, so they also work for markup that the circuit renders later (answers are rendered server-side).
const chat = {
    bound: false,
    target: null,
    bindComposer() {
        if (chat.bound) return;
        chat.bound = true;
        // Images and files pasted or dropped on the chat go to the attachment inputs of the composer (ChatAttachmentBar.razor); without an
        // input for a kind (no plugin) its button opens the dialog that names the plugin. A drop never makes the browser open the file.
        const carriesFiles = (event) => event.target instanceof Element && event.target.closest(".ci-chat-page") !== null
            && [...(event.dataTransfer?.types ?? [])].includes("Files");
        document.addEventListener("dragover", (event) => { if (carriesFiles(event)) event.preventDefault(); });
        document.addEventListener("drop", (event) => {
            if (!carriesFiles(event)) return;
            event.preventDefault();
            chat.attach(event.target.closest(".ci-chat-page"), event.dataTransfer.files);
        });
        document.addEventListener("paste", (event) => {
            const page = event.target instanceof Element ? event.target.closest(".ci-chat-composer") : null;
            // With text on the clipboard (office applications add a picture of it) the text is what was meant.
            if (!page || !event.clipboardData?.files.length || event.clipboardData.getData("text/plain")) return;
            event.preventDefault();
            chat.attach(page, event.clipboardData.files);
        });
        document.addEventListener("keydown", (event) => {
            const target = event.target;
            if (!(target instanceof HTMLTextAreaElement) || !target.hasAttribute("data-ci-submit-on-enter")) return;
            if (event.key !== "Enter" || event.shiftKey || event.ctrlKey || event.altKey || event.metaKey || event.isComposing) return;
            event.preventDefault();
            if (target.form && target.value.trim().length > 0) target.form.requestSubmit();
        });
        document.addEventListener("input", (event) => {
            const target = event.target;
            if (target instanceof HTMLTextAreaElement && target.hasAttribute("data-ci-autosize")) chat.autosize(target);
        });
        // Leaving an empty composer drops a text direction chosen while it had the focus (see resetDirection).
        document.addEventListener("focusout", (event) => {
            const target = event.target;
            if (target instanceof HTMLTextAreaElement && target.hasAttribute("data-ci-autosize")) chat.resetDirection(target);
        });
        // Capture phase: a citation opens the sources side sheet instead of the fragment link (before Blazor's link navigation sees the click).
        document.addEventListener("click", (event) => {
            const element = event.target instanceof Element ? event.target : null;
            const citation = element?.closest("a.ci-cite[data-source]");
            const answer = citation?.closest("[data-message-id]");
            if (!citation || !answer || !chat.target || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey) return;
            event.preventDefault();
            event.stopPropagation();
            chat.target.invokeMethodAsync("OpenSourceFromCitation", Number(answer.getAttribute("data-message-id")), citation.getAttribute("data-source"))
                .catch(() => { /* circuit gone */ });
        }, true);
        document.addEventListener("click", async (event) => {
            const element = event.target instanceof Element ? event.target : null;
            const button = element?.closest("[data-ci-copy-code]");
            if (!button) return;
            const code = button.closest(".ci-md-code")?.querySelector("pre code");
            if (!code) return;
            const ok = await copyText(code.textContent || "");
            if (!ok) return;
            const label = button.textContent;
            button.textContent = button.getAttribute("data-copied") || label;
            setTimeout(() => { button.textContent = label; }, 1600);
        });
    },
    attach(root, files) {
        for (const kind of ["image", "file"]) {
            const list = [...files].filter((file) => file.type.startsWith("image/") === (kind === "image"));
            if (!list.length) continue;
            const input = root.querySelector(`input[type=file][data-ci-attach="${kind}"]`);
            if (!input) {
                root.querySelector(`[data-ci-attach-button="${kind}"]`)?.click();
                continue;
            }
            if (input.disabled) continue;
            const data = new DataTransfer();
            list.forEach((file) => data.items.add(file));
            input.files = data.files;
            input.dispatchEvent(new Event("change", { bubbles: true }));
        }
    },
    /** The component that opens sources for citation links (a DotNetObjectReference). */
    register(target) { chat.target = target; },
    unregister() { chat.target = null; },
    /** Grows a textarea with its content up to its CSS max-height. */
    autosize(textarea) {
        if (typeof textarea === "string") textarea = document.getElementById(textarea);
        if (!textarea) return;
        textarea.style.height = "auto";
        textarea.style.height = Math.min(textarea.scrollHeight + 2, 320) + "px";
    },
    /**
     * On Windows, Chromium browsers switch the text direction of the focused field with Ctrl+Shift (right keys: right-to-left, left keys:
     * left-to-right) when a right-to-left keyboard layout is installed, and record it as a dir attribute on the element. The attribute
     * outlives the text: after sending, the empty composer kept it, so the placeholder moved to the other side and the caret blinked
     * right after it. An empty composer therefore returns to the page's direction (the direction belongs to the text being written).
     */
    resetDirection(textarea) {
        if (typeof textarea === "string") textarea = document.getElementById(textarea);
        if (textarea instanceof HTMLTextAreaElement && textarea.value === "" && textarea.hasAttribute("dir")) textarea.removeAttribute("dir");
    },
    /** The page emptied the composer (question sent): shrink it and drop the direction of the sent text. */
    cleared(id) {
        chat.autosize(id);
        chat.resetDirection(id);
    },
    /** Keeps the end of the log in view: always when forced, otherwise only while the reader is (nearly) at the end. */
    scrollToEnd(id, force) {
        const scroller = document.getElementById(id);
        if (!scroller) return;
        const distance = scroller.scrollHeight - scroller.scrollTop - scroller.clientHeight;
        if (force || distance < 160) scroller.scrollTop = scroller.scrollHeight;
    },
    isNarrow() { return window.matchMedia("(max-width: 859.98px)").matches; },
    /** Per-browser view preference (sidebar collapsed); storage may be unavailable. */
    getPref(name) {
        try { return localStorage.getItem("ci-chat-" + name); } catch { return null; }
    },
    setPref(name, value) {
        try { localStorage.setItem("ci-chat-" + name, value); } catch { /* ignored */ }
    },
    focus(id) { document.getElementById(id)?.focus(); },
    /** The unsent question saved before a language switch on this page (removed once read). */
    takeDraft() {
        try {
            const value = sessionStorage.getItem("ci-chat-draft");
            if (!value) return null;
            sessionStorage.removeItem("ci-chat-draft");
            const draft = JSON.parse(value);
            return draft && draft.path === location.pathname && typeof draft.text === "string" ? draft.text.slice(0, 4000) : null;
        } catch { return null; }
    },
    /** Scrolls an element (e.g. the opened source cards of an answer) into view inside the log, as little as needed. */
    reveal(id) {
        const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
        document.getElementById(id)?.scrollIntoView({ block: "nearest", behavior: reduce ? "auto" : "smooth" });
    },
};

/** Media queries for layout decisions of components (e.g. a details pane that replaces its list on narrow screens). */
const media = {
    matches(query) { return window.matchMedia(query).matches; },
};

// Global search of the top bar (Components/Shared/GlobalSearch.razor). The component handles the keys on the server; here the browser's
// default actions of those keys are suppressed while the field has the focus (arrow keys would move the caret, Enter submit, Escape clear
// the field, Tab leave it while the results have several groups), a click or focus outside closes the results, the active option scrolls
// into view, and recent searches and opened items are kept per user in this browser (localStorage; nothing is sent to the server).
const RECENT_PREFIX = "ci-gs-recent:";
const RECENT_MAX = 6;

const palette = {
    root: null,
    target: null,
    bound: false,
    bind(root, reference) {
        palette.root = root;
        palette.target = reference;
        // The shortcut hint shows the Command key on Apple devices.
        const hint = root?.querySelector(".ci-gs-kbd");
        if (hint && /Mac|iPhone|iPad/.test(navigator.platform || "")) hint.textContent = "⌘ K";
        if (palette.bound) return;
        palette.bound = true;
        document.addEventListener("keydown", (event) => {
            const input = event.target;
            if (!(input instanceof HTMLInputElement) || !input.hasAttribute("data-ci-gs-input") || event.isComposing) return;
            const root = input.closest("[data-ci-gs]");
            const open = root?.getAttribute("data-open") === "true";
            if (event.altKey || event.ctrlKey || event.metaKey) return;
            if (event.key === "ArrowDown" || event.key === "ArrowUp" || event.key === "Enter") event.preventDefault();
            else if (event.key === "Escape" && open) event.preventDefault();
            else if (event.key === "Tab" && open && root?.getAttribute("data-groups") === "true") event.preventDefault();
        });
        const outside = (event) => {
            const root = palette.root;
            const target = event.target instanceof Node ? event.target : null;
            if (!root || !palette.target || root.getAttribute("data-open") !== "true" || (target && root.contains(target))) return;
            palette.target.invokeMethodAsync("CloseAsync").catch(() => { /* circuit gone */ });
        };
        document.addEventListener("pointerdown", outside, true);
        document.addEventListener("focusin", outside, true);
    },
    unbind() {
        palette.root = null;
        palette.target = null;
    },
    /** Ctrl/Cmd+K: focuses the field (its text selected) and opens the results. */
    activate(input) {
        focusElement(input, true);
        palette.target?.invokeMethodAsync("OpenAsync").catch(() => { /* circuit gone */ });
    },
    /** Scrolls the active option into view inside the list. */
    reveal(id) {
        document.getElementById(id)?.scrollIntoView({ block: "nearest" });
    },
    /** Sets the field's text (recent search chosen, field emptied after opening a result); the caret goes to the end. */
    setValue(id, value) {
        const input = document.getElementById(id);
        if (!(input instanceof HTMLInputElement)) return;
        input.value = value;
        input.setSelectionRange(value.length, value.length);
    },
    read(user) {
        try {
            const value = JSON.parse(localStorage.getItem(RECENT_PREFIX + user) || "null");
            const searches = Array.isArray(value?.searches) ? value.searches.filter((s) => typeof s === "string").slice(0, RECENT_MAX) : [];
            // Only same-site paths are kept (the component checks them again before navigating).
            const items = Array.isArray(value?.items)
                ? value.items.filter((i) => i && typeof i.id === "string" && typeof i.title === "string" && typeof i.href === "string"
                    && i.href.startsWith("/") && !i.href.startsWith("//")).slice(0, RECENT_MAX)
                : [];
            return { searches, items };
        } catch {
            return { searches: [], items: [] };
        }
    },
    /** Recent searches and opened items of the user in this browser. */
    recent(user) {
        return user ? palette.read(user) : { searches: [], items: [] };
    },
    /** Records a search (when not empty) and an opened item (when given), most recent first. */
    remember(user, search, item) {
        if (!user) return;
        const state = palette.read(user);
        if (typeof search === "string" && search.trim()) {
            const text = search.trim().slice(0, 200);
            state.searches = [text, ...state.searches.filter((s) => s.toLowerCase() !== text.toLowerCase())].slice(0, RECENT_MAX);
        }
        if (item && typeof item.href === "string") state.items = [item, ...state.items.filter((i) => i.id !== item.id)].slice(0, RECENT_MAX);
        try { localStorage.setItem(RECENT_PREFIX + user, JSON.stringify(state)); } catch { /* storage unavailable */ }
    },
    clearRecent(user) {
        try { localStorage.removeItem(RECENT_PREFIX + user); } catch { /* storage unavailable */ }
    },
    /**
     * Focuses a field once its page has rendered it (a setting chosen in the global search): pages load their data after the
     * navigation, so the field appears a moment later. Gives up after the timeout (the page may deny access).
     */
    focusWhenReady(id, timeoutMs = 10000) {
        const started = Date.now();
        const attempt = () => {
            const element = document.getElementById(id);
            if (element) {
                // After the navigation's own focus handling (the page heading).
                setTimeout(() => {
                    if (!form.focusField(id)) return;
                    const field = element.closest(".ci-field, .ci-check") || element;
                    field.classList.remove("ci-field-flash");
                    void field.offsetWidth;
                    field.classList.add("ci-field-flash");
                    setTimeout(() => field.classList.remove("ci-field-flash"), 2000);
                }, 80);
                return;
            }
            if (Date.now() - started < timeoutMs) setTimeout(attempt, 100);
        };
        attempt();
    },
};

const pluginFeatures = {
    technical() { return stored("ci-plugin-feature-names") === "1"; },
    setTechnical(show) { store("ci-plugin-feature-names", show ? "1" : null); }
};
// Import a signed-in user's existing selection when upgrading from a previous page wrapper.
const pageTabs = {
    focus(id, address, heading) {
        // The user can have moved on while Blazor was awaiting data, storage or the panel render: to another address or to a tab. Also the
        // tab the link opened keeps the focus, or the next arrow key does nothing.
        const current = () => location.href === address && !document.activeElement?.closest("[data-ci-page-tabs] [role=tab]");
        if (!current()) return true;
        return heading ? goToFragment(id, false) : reveal(id, 10000, current);
    },
    anchorTab(id) {
        return document.getElementById(id)?.closest("[data-page-tab]")?.dataset.pageTab ?? null;
    },
    read(page, user) {
        if (!user) return null;
        const current = stored("ci.tab." + user + "." + page);
        if (current !== null) return current;
        if (page === "admin.models" || page === "admin.ai-models") return stored("ci-tab:" + user + ":" + page.slice(6));
        return stored("ci.page-tab." + user + "." + page) ?? stored("ci-page-tab:" + user + ":" + page);
    },
    write(page, user, key) {
        if (user) store("ci.tab." + user + "." + page, key);
    }
};

// The sidebar of narrow windows is a drawer (UI/AppShell.razor, css/layout.css): while it is open the page behind it is inert, so Tab and
// screen readers stay in the menu; the focus moves into it and, when it closes, back to the menu button (after a navigation: to the new
// page). A wide window shows the sidebar beside the page, so nothing is inert there.
const DRAWER_QUERY = "(max-width: 1023.98px)";
const shell = {
    open: false,
    openedAt: "",
    apply() {
        const modal = shell.open && window.matchMedia(DRAWER_QUERY).matches;
        for (const element of document.querySelectorAll(".ci-shell-main, .ci-skip-link")) element.inert = modal;
    },
    drawer(open) {
        shell.open = open;
        shell.apply();
        const sidebar = document.getElementById("ci-sidebar");
        if (!sidebar) return;
        if (open) {
            shell.openedAt = location.pathname;
            (sidebar.querySelector("[aria-current='page']") || sidebar.querySelector("a[href], button"))?.focus();
            return;
        }
        const active = document.activeElement;
        if (active && active !== document.body && !sidebar.contains(active)) return;
        const target = location.pathname === shell.openedAt ? document.querySelector(".ci-topbar-drawer")
            : document.querySelector("#ci-main h1[tabindex]") || document.getElementById("ci-main");
        target?.focus({ preventScroll: true });
    },
};
if (window.matchMedia) window.matchMedia(DRAWER_QUERY).addEventListener("change", () => shell.apply());

// The browser's operating system for the download of the client agent (the platform only, never the full user agent).
function clientPlatform() {
    return (navigator.userAgentData && navigator.userAgentData.platform) || navigator.platform || "";
}

window.ci = { shell, pageTabs, pluginFeatures, theme, copyText, dialog, focus: focusElement, scrollToId, reveal, goToFragment, downloadText, downloadUrl, printElement, measure, visibility, chat, form, palette, media, localTimes, clientPlatform };

// Popups of the page (menus such as the user menu, Components/UI/Menu; listboxes such as the chat's model picker; the language picker):
// one shared way to close them. A component registers its open popup with ci.popup.bind(root, owner, trigger); a press (mouse, pen or
// touch) or a focus outside the root closes it (owner.CloseFromOutside()), and so does Escape pressed outside it, which also returns the
// focus to the trigger (Escape inside is handled by the component itself). The language picker (<details data-ci-langpick>) closes the same
// way without registering. A position: fixed backdrop is not used: the top bar's backdrop filter makes it the containing block of fixed
// descendants, so such a backdrop only covered the top bar and clicks on the page did not close the user menu.
const popup = {
    open: new Map(),
    bind(root, reference, trigger) {
        if (!root || !reference) return;
        popup.open.set(root, { owner: reference, trigger: trigger || null });
    },
    unbind(root) {
        popup.open.delete(root);
    },
    /** Closes every registered popup and open language picker that does not contain the target; returns the closed triggers. */
    closeOutside(target, viaKeyboard) {
        const triggers = [];
        for (const [element, entry] of Array.from(popup.open)) {
            if (target && element.contains(target)) continue;
            popup.open.delete(element);
            if (!element.isConnected) continue;
            entry.owner.invokeMethodAsync("CloseFromOutside").catch(() => { /* circuit gone */ });
            if (entry.trigger) triggers.push(entry.trigger);
        }
        for (const picker of document.querySelectorAll("details[data-ci-langpick][open]")) {
            if (target && picker.contains(target)) continue;
            closeLangPicker(picker, false);
            const summary = picker.querySelector("summary");
            if (summary) triggers.push(summary);
        }
        if (viaKeyboard && triggers.length > 0 && typeof triggers[0].focus === "function") triggers[0].focus();
        return triggers;
    },
};

{
    const outside = (event) => popup.closeOutside(event.target instanceof Node ? event.target : null, false);
    document.addEventListener("pointerdown", outside, true);
    document.addEventListener("focusin", outside, true);
    document.addEventListener("keydown", (event) => {
        if (event.key !== "Escape" || event.defaultPrevented || event.isComposing) return;
        // An open modal dialog handles its own Escape (popups outside it are already closed: the focus moved into the dialog).
        if (document.querySelector("dialog[open]")) return;
        const target = event.target instanceof Node ? event.target : null;
        // Escape inside a popup is the component's (it closes and returns the focus itself).
        const inside = Array.from(popup.open.keys()).some((element) => target && element.contains(target))
            || Array.from(document.querySelectorAll("details[data-ci-langpick][open]")).some((picker) => target && picker.contains(target));
        if (inside) return;
        if (popup.closeOutside(null, true).length > 0) event.preventDefault();
    });
}

// Listbox popups (the chat's model picker, Components/Shared/Chat/ChatModelPicker): the component handles the keys; this suppresses the
// browser's default actions of those keys (scrolling the page or the list, Space and Enter). Closing on a click or focus outside: popup.
const listbox = {
    bind(root, reference) {
        popup.bind(root, reference, null);
    },
    unbind(root) {
        popup.unbind(root);
    },
    /** Scrolls the active option into view inside the list. */
    reveal(id) {
        document.getElementById(id)?.scrollIntoView({ block: "nearest" });
    },
};

// The list's keys, and the closed picker's button (↑/↓ open the list instead of scrolling the page).
const LISTBOX_KEYS = ["ArrowDown", "ArrowUp", "Home", "End", "PageUp", "PageDown", "Enter", " ", "Escape"];
document.addEventListener("keydown", (event) => {
    const target = event.target;
    if (!(target instanceof Element) || event.altKey || event.ctrlKey || event.metaKey || event.isComposing) return;
    if (target.hasAttribute("data-ci-listbox") && LISTBOX_KEYS.includes(event.key)) event.preventDefault();
    else if (target.hasAttribute("data-ci-listbox-trigger") && (event.key === "ArrowDown" || event.key === "ArrowUp")) event.preventDefault();
});

window.ci.listbox = listbox;
window.ci.popup = popup;

export { theme, copyText, dialog, focusElement, scrollToId, reveal, goToFragment, downloadText, measure, visibility, chat, form, palette, media };
