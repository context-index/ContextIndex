// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Wizards (ES module, Components/Pages/Projects/ProjectCreatePage): what happens when the step changes.

/**
 * The step changed (Next, Back, a step in the stepper). When the top of the step (by id) is hidden under the top bar, above the
 * window or in its lower half, the window scrolls it to the top; only the window scrolls, so the side navigation and the top bar stay
 * where they are. Then the focus moves to the step's first heading, so its question is seen and announced. False when the step is
 * not on the page.
 */
export function showStep(id) {
    const step = id ? document.getElementById(id) : null;
    if (!step) return false;
    const heading = step.querySelector("h1, h2, h3, h4") ?? step;
    if (!heading.hasAttribute("tabindex")) heading.setAttribute("tabindex", "-1");
    const reduce = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    // The top bar is sticky: html carries scroll-padding-top for its one-row height (css/base.css). On phones it wraps to more rows, so
    // its real height counts as well.
    const padding = parseFloat(getComputedStyle(document.documentElement).scrollPaddingTop) || 0;
    const bar = document.querySelector(".ci-shell-topbar");
    const clear = Math.max(padding, bar ? bar.offsetHeight + 12 : 0);
    const top = step.getBoundingClientRect().top;
    if (top < clear || top > window.innerHeight / 2) window.scrollBy({ top: top - clear, behavior: reduce ? "auto" : "smooth" });
    heading.focus({ preventScroll: true });
    return true;
}
