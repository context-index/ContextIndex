// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// The reconnection dialog (Components/Layout/ReconnectModal.razor, docs/design-system.md#reconnection).
// blazor.web.js uses the element with the id "components-reconnect-modal" instead of its default dialog and reports every state of a
// lost connection as a "components-reconnect-state-changed" event: show, retrying (attempt and seconds to the next attempt), failed,
// paused (the server paused the circuit), resume-failed, rejected (the server no longer has the circuit) and hide. This script opens
// the modal dialog, shows the text of the state (all texts are in the markup in the UI language: nothing comes from the server while
// the connection is down) and runs the buttons. Colours come from the theme tokens of <html data-theme>, so a theme change applies too.
(function () {
    "use strict";
    var dialog = document.getElementById("components-reconnect-modal");
    if (!dialog) return;
    var live = dialog.querySelector("[data-reconnect-live]");
    var countdown = dialog.querySelector("[data-reconnect-countdown]");
    var foot = dialog.querySelector(".ci-reconnect-foot");
    var title = dialog.querySelector(".ci-reconnect-title");
    var message = dialog.querySelector(".ci-reconnect-message");
    var language = dialog.getAttribute("data-plural-lang") || "en";
    var forms = {};
    try { forms = JSON.parse(dialog.getAttribute("data-retrying") || "{}"); } catch (e) { /* the countdown falls back to no text */ }
    var state = "reconnecting";
    var opener = null;

    // The plural category of a count, as PluralRules.Select (Localization/PluralFormat.cs) decides it on the server.
    function category(n) {
        var abs = Math.abs(n), integer = Math.floor(abs), whole = integer === abs;
        if (language === "ar") {
            if (!whole) return "other";
            var mod100 = integer % 100;
            if (integer === 0) return "zero";
            if (integer === 1) return "one";
            if (integer === 2) return "two";
            if (mod100 >= 3 && mod100 <= 10) return "few";
            if (mod100 >= 11 && mod100 <= 99) return "many";
            return "other";
        }
        if (language === "fr") return integer === 0 || integer === 1 ? "one" : "other";
        return whole && integer === 1 ? "one" : "other";
    }

    function retryingText(seconds) {
        var form = forms[category(seconds)] || forms.other || "";
        return form.split("{0}").join(String(seconds));
    }

    function visibleText(element) {
        var parts = [];
        element.querySelectorAll("[data-reconnect-for]").forEach(function (part) { if (!part.hidden) parts.push(part.textContent.trim()); });
        return parts.join(" ");
    }

    function setState(next, seconds) {
        if (next === "retrying" && countdown) countdown.textContent = retryingText(seconds);
        var changed = next !== state;
        state = next;
        dialog.setAttribute("data-state", next);
        var firstAction = null;
        dialog.querySelectorAll("[data-reconnect-for]").forEach(function (element) {
            var shown = element.getAttribute("data-reconnect-for").split(" ").indexOf(next) >= 0;
            element.hidden = !shown;
            if (shown && element.hasAttribute("data-reconnect-action") && element.classList.contains("ci-btn-primary")) firstAction = element;
        });
        if (foot) foot.hidden = !foot.querySelector("[data-reconnect-action]:not([hidden])");
        if (!changed) return;
        // Each new state is announced once; the countdown itself changes every second and is not announced.
        if (live && dialog.open) live.textContent = visibleText(title) + ". " + visibleText(message);
        if (dialog.open) (firstAction || dialog).focus();
    }

    function open() {
        if (dialog.open) return;
        opener = document.activeElement;
        if (live) live.textContent = "";
        try { dialog.showModal(); } catch (e) { dialog.setAttribute("open", ""); }
        var action = dialog.querySelector("[data-reconnect-action].ci-btn-primary:not([hidden])");
        (action || dialog).focus();
    }

    function close() {
        document.removeEventListener("visibilitychange", retryWhenVisible);
        if (dialog.open) dialog.close();
        if (opener && opener.isConnected && typeof opener.focus === "function") opener.focus();
        opener = null;
    }

    async function retry() {
        document.removeEventListener("visibilitychange", retryWhenVisible);
        setState("reconnecting");
        try {
            // true: reconnected; false: the server was reached but no longer has the circuit; an exception: still unreachable.
            if (await Blazor.reconnect()) { close(); return; }
            if (await Blazor.resumeCircuit()) close(); else location.reload();
        } catch (e) {
            setState("failed");
            document.addEventListener("visibilitychange", retryWhenVisible);
        }
    }

    async function resume() {
        try {
            if (await Blazor.resumeCircuit()) close(); else location.reload();
        } catch (e) {
            setState("resume-failed");
        }
    }

    function retryWhenVisible() {
        if (document.visibilityState === "visible") retry();
    }

    dialog.addEventListener("components-reconnect-state-changed", function (event) {
        var detail = event.detail || {};
        switch (detail.state) {
            case "show": setState("reconnecting"); open(); break;
            case "retrying":
                open();
                if (detail.currentAttempt > 1 && detail.secondsToNextAttempt > 0) setState("retrying", detail.secondsToNextAttempt);
                else setState("reconnecting");
                break;
            case "paused": open(); setState("paused"); break;
            case "failed":
                open();
                setState("failed");
                document.addEventListener("visibilitychange", retryWhenVisible);
                break;
            case "resume-failed": open(); setState("resume-failed"); break;
            case "rejected": location.reload(); break;
            case "hide": close(); setState("reconnecting"); break;
        }
    });

    // The connection is not back until blazor.web.js says so: Escape does not close the dialog.
    dialog.addEventListener("cancel", function (event) { event.preventDefault(); });

    dialog.addEventListener("click", function (event) {
        var button = event.target.closest && event.target.closest("[data-reconnect-action]");
        if (!button || button.hidden) return;
        var action = button.getAttribute("data-reconnect-action");
        if (action === "retry") retry();
        else if (action === "resume") resume();
        else if (action === "reload") location.reload();
    });
})();
