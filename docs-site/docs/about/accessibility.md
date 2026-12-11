---
title: Accessibility statement
description: How accessible the ContextIndex web interface is. The standard (WCAG 2.2 level AA, which includes the WCAG 2.1 level AA that eCH-0059 requires), the conformance reached, the known gaps and their planned fixes, how the audit was done and how to report a barrier.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex should work for everyone who administers or uses it, also with a keyboard only, a screen reader, a magnifier or in a
right-to-left language. This statement says how far the web interface gets there today, without rounding up.

## Standard and scope {#scope}

The target is **WCAG 2.2 level AA**. It includes every criterion of WCAG 2.1 level AA, the level the Swiss accessibility standard
**eCH-0059** (version 3) and the European standard EN 301 549 refer to, and adds six criteria at levels A and AA.

The statement covers the web interface of ContextIndex as it is in this version of the documentation: the pages of the application
(workspace, monitoring, AI, developer and administration pages) with their tabs, dialogs and side sheets, the sign-in pages and the
first-run setup, in the light theme of ContextIndex and in the dark theme of the [Dark Mode](../plugins/dark-mode.mdx) plugin. The
interface was tested in English and in Arabic (right to left); the other seven UI languages use the same pages and layout and were
not tested one by one. Not covered:

- pages and settings that [plugins](../administration/plugins) add to the interface (only the frame around them was checked, with an
  example plugin);
- the interactive API reference at `/api/docs`, which is a third-party component;
- this documentation website, the command line and the MCP and HTTP interfaces.

## Conformance status {#conformance-status}

**ContextIndex partially conforms to WCAG 2.2 level AA.** *Partially conforms* means that some parts of the interface do not fully
conform yet. The ones we know are listed under [Known gaps](#known-gaps). Not every criterion was tested (see
[How it was tested](#how-it-was-tested)), so this is no claim that everything else conforms.

What the audit checked and found working:

- **Keyboard:** the main flows work with the keyboard alone: moving through the sidebar, the menu of narrow windows, saving and
  discarding settings, dialogs and side sheets, the global search, the user menu and the plugin store. The first <kbd>Tab</kbd> from
  the top of a page reaches <span class="ci-ui" data-key="SkipToContent">Skip to content</span>. After a page change the focus moves to the new page's heading or
  stays on the menu entry you used. <kbd>Esc</kbd> closes dialogs, side sheets, menus and the global search, and the focus returns to
  the control that opened them. While the menu of a narrow window is open, the page behind it cannot be reached. After you save or
  discard settings, the focus goes back to where you were. See [Keyboard](../user-guide/interface#keyboard) for the keys.
- **Structure:** each page has one main heading, landmarks for the navigation, the top bar and the main content, and the language and
  writing direction of the chosen UI language (`lang`, and `dir="rtl"` in Arabic).
- **Names and states:** icon-only buttons have an accessible name, form fields have labels, and hints and error messages are linked
  to their fields. Toasts, progress and search results are announced through live regions.
- **Colour:** text reaches the required contrast in both themes, and form control borders and focus indicators reach at least 3:1
  against every surface in both themes. Status is never shown by colour alone, and links inside running text are underlined.
- **Zoom and small screens:** the pages reflow at 640 and 320 CSS pixels (a 1280-pixel window at 200 % and 400 % zoom) without
  scrolling sideways; wide tables and code scroll inside their own box.
- **Motion:** animations follow the operating system's *reduce motion* setting; with it, nothing keeps moving
  ([Animations and reduced motion](../user-guide/interface#reduced-motion)).
- **Right to left:** in Arabic the layout is mirrored (the sidebar on the right, mirrored arrows), while code, paths and numbers stay
  left to right.
- **The criteria WCAG 2.2 added:**
  - *2.4.11 Focus Not Obscured:* the sticky top bar and the sticky save bar never cover the control that has the focus; the page keeps
    room for both when it scrolls to it.
  - *2.5.7 Dragging Movements:* nothing needs dragging. The graph canvas can also be moved without it: click a node and use the zoom
    buttons, which bring the selected node to the middle; <span class="ci-ui" data-key="FitToView">Fit to view</span> shows the whole graph.
  - *2.5.8 Target Size:* buttons and fields are at least 32 pixels high; smaller links and the (i) of an explanation are at least
    24 pixels or keep that distance to their neighbours.
  - *3.2.6 Consistent Help:* help and the documentation are always in the same place, in the top bar and the user menu.
  - *3.3.7 Redundant Entry:* the first-run setup and the new-project steps keep what you entered when you go back; only the new password
    is asked twice, to confirm it.
  - *3.3.8 Accessible Authentication:* signing in needs no puzzle or memory test. Password managers can fill in the user name, the
    password and the one-time code, pasting is allowed, and passkeys and sign-in links by e-mail need no password at all.

## Known gaps {#known-gaps}

| Barrier | WCAG criterion | Planned fix |
|---|---|---|
| No person has yet gone through the interface with screen readers (NVDA, JAWS, VoiceOver, TalkBack) or other assistive technology, and people with disabilities have not tested it. Automated checks and a review of the source code cannot find every barrier. | All | A test with screen readers and with users, before the first public release. |
| Not systematically tested: text spacing, content that appears on hover or focus, time limits, the wording of text alternatives, headings and error suggestions, enlarging the text alone, and keyboard operation outside the main flows (for example in the interactive graph). | Among others 1.4.12, 1.4.13, 2.2.1, 2.1.1 | Part of the test with screen readers and with users. |

The "Index" part of the ContextIndex wordmark in the sidebar is set in the brand colour, below 4.5:1 in the light theme. That is not
a gap: WCAG exempts text that is part of a logo, and the link around the wordmark has its own accessible name.

## How it was tested {#how-it-was-tested}

The audit was first done on 28 November 2026, extended and repeated on 3 December 2026, and extended to the criteria of WCAG 2.2 on
**11 December 2026** on the development version of ContextIndex. All of it is automated tests in a real browser and a review of the source code; it includes no manual test by a person.

- **Rules:** [axe-core](https://github.com/dequelabs/axe-core) 4.13 with the WCAG 2.0, 2.1 and 2.2 level A and AA rules, run in Chromium
  through Playwright on 78 page addresses (69 signed in as an administrator, 9 without a sign-in) and every further tab of the tabbed
  pages, the first-run setup, the second sign-in step with an authenticator app, the consent page for applications, a chat
  conversation with an answer, the plugin store with plugins and its detail sheet, two dialogs, the notifications side sheet, the
  global search and the user menu. Each in English and Arabic (a few intermediate steps in English only), in the light theme and in
  the dark theme. The dark theme was tested with a stand-in that has the colour values of the Dark Mode plugin.
- **Browser checks** of what axe cannot decide: the language and direction of pages, the skip link and the landmarks, a visible focus
  on the first 40 controls the keyboard reaches on three pages, no keyboard trap there, <kbd>Esc</kbd> and the return of the focus for
  dialogs and popups, the keyboard flows named above, no sideways scrolling at 640 and 320 CSS pixels on each page and tab, and no
  endless movement with reduced motion.
- **Review of the source code** of the shared components (dialogs, menus, form fields, toasts, progress bars, charts, tables) and the
  right-to-left style sheet, and calculation of the contrast of the colour tokens. The WCAG 2.2 criteria that axe cannot decide (focus
  not obscured, dragging, consistent help, redundant entry, accessible authentication) were checked in the source code: the sticky bars,
  every drag interaction, the help links of the shell, the steps of the multi-step forms and the sign-in pages.

The findings are in the audit document of the repository (`docs/ACCESSIBILITY-AUDIT.md`).

## Check accessibility yourself {#check-yourself}

**WCAG** (the Web Content Accessibility Guidelines of the W3C) is the international standard that makes web software usable for people
with low vision, people who use only a keyboard, colour-blind people and people who use a screen reader. The Swiss standard eCH-0059 is
based on it. You do not need special tools to find most barriers:

1. **Keyboard only:** put the mouse aside. <kbd>Tab</kbd> and <kbd>Shift</kbd>+<kbd>Tab</kbd> move between the controls,
   <kbd>Enter</kbd> opens or activates them, <kbd>Esc</kbd> closes dialogs and menus. A visible focus frame must always show where you
   are, and you must never get stuck.
2. **Screen reader:** on Windows, start Narrator with <kbd>Ctrl</kbd>+<kbd>Win</kbd>+<kbd>Enter</kbd>; on macOS, VoiceOver with
   <kbd>Cmd</kbd>+<kbd>F5</kbd>; on Linux, Orca. Every button, field and message should be read out with a meaningful name.
3. **Zoom and narrow windows:** zoom to 200 % (<kbd>Ctrl</kbd> or <kbd>Cmd</kbd> and <kbd>+</kbd>) or make the window very narrow
   (320 pixels). Nothing may disappear, be cut off or overlap.
4. **Automatic scan:** install the free browser extension *axe DevTools*, open its tab in the browser's developer tools and choose
   *Scan all of my page*. It finds missing names, low contrast and invalid ARIA.

**For developers:** the automated audit runs with the end-to-end tests:

```bash
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
```

A new serious or critical axe-core violation fails the tests, and so does a page that scrolls sideways at 200 % or 400 % zoom or
keeps moving with reduced motion. Known axe violations that were reviewed and accepted for now are listed in
`tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json`, each with the rule, the page, the element, the reason and the planned
fix; the change that fixes one removes its entry, so the baseline only ever shrinks.

If you find a barrier, report it as described under [Feedback and contact](#feedback).

## Feedback and contact {#feedback}

If something in ContextIndex is hard or impossible to use for you, please tell us. Open an issue in the
[ContextIndex repository](https://github.com/context-index/ContextIndex/issues) and add the label `accessibility`. Describe the page,
what you tried to do, what happened, and your browser and assistive technology (for example *Firefox with NVDA*). A barrier that stops
a task is fixed like any other bug that stops a task.

## Related pages {#related}

- [The interface](../user-guide/interface): the parts every page shares, the keyboard and the phone layout
- [Localization](../developer-guide/localization): the nine languages and the right-to-left layout
- [Design system](../developer-guide/design-system): the colour tokens and the components
