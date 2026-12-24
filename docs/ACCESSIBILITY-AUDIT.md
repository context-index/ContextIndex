<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Accessibility audit (WCAG 2.2 AA, eCH-0059)

Internal findings of the accessibility audit of the web interface. The public summary is the accessibility statement of the documentation
site (`docs-site/docs/about/accessibility.md`, "Accessibility statement"); keep both in step.

- **Date:** first audit 2026-11-28 (branch `feature/accessibility-audit`, based on `main` at `287358517`); extended and repeated 2026-12-03
  (branch `feature/a11y-audit`, based on `main` at `67f842ea4`); extended to the criteria of WCAG 2.2 on 2026-12-11 (branch
  `maintainer/docs-mcp-wcag`, see [WCAG 2.2 criteria](#wcag-22-criteria-2026-12-11)).
- **Target:** WCAG 2.2 level AA. It includes WCAG 2.1 level AA, the level eCH-0059 version 3 (and EN 301 549) refers to.
- **Result:** **partially conforms.** No serious or critical axe-core violation is left that is not in the reviewed baseline; the open
  points are listed under [Open findings](#open-findings). Not every success criterion was tested.
- **Scope:** the routable pages of the application (69 signed in as an administrator, 9 anonymous) with every tab, the first-run setup,
  the second sign-in step, the OAuth consent page, a chat conversation, the plugin store with plugins, the main dialogs and popups, in
  English and Arabic (right to left), light and dark theme. The dark theme is the Dark Mode plugin's (premium repository); the tests offer
  the in-repository documentation stand-in with the same colour tokens (`tools/showcase/Docs/DocsDarkModePlugin.cs`).

## Method

| Part | Where | What |
|---|---|---|
| Automated rules | `PageAudit` (axe-core 4.13, `Deque.AxeCore.Playwright` 4.13.0, bundled with the test package: no CDN) | Rule tags `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa` (2.5.8 Target Size); every view in the light and the dark theme; a new serious or critical violation fails |
| Reflow and zoom | `PageAudit` | No horizontal page scroll at 640 x 512 and 320 x 640 CSS px (a 1280 x 1024 window at 200 % and 400 %) on every page and tab |
| Reduced motion | `PageAudit` | With `prefers-reduced-motion: reduce` no endless animation moves or scales a box (`MotionTests` checks every animation of the catalogue) |
| Pages and dialogs | `AccessibilityTests` | Every page and tab; `lang` / `dir`; skip link, landmarks; visible focus on the first 40 Tab stops of three pages (light); Escape and focus return of dialogs, side sheet, global search, user menu |
| Pages that need other fixtures | `AccessibilityAccountTests`, `AccessibilityFeatureTests` | First-run setup, recovery codes, authenticator setup and second step, required second factor, OAuth consent; an answered chat conversation; the plugin store with plugins and its detail sheet (keyboard) |
| Keyboard flows | `AccessibilityKeyboardTests`, `SettingsConsistencyTests` | Sidebar navigation without reloading the shell, the menu of narrow windows, saving and discarding settings |
| Design tokens | `AccessibilityMarkupTests` (component tests) | Contrast of every text token on every surface (4.5:1), control borders, focus indicator and accent (3:1) of the light theme |
| Code review | shared components | Dialog, Drawer, Menu, TextField, Select, NumberField, Checkbox, PathInput, RadioCards, SegmentedControl, ToastHost, ProgressBar, BarChart, BarList, DataTable, StatusChip, GlobalSearch, NotificationBell, `css/rtl.css`, `css/tokens.css`, `Routes.razor` |

Not done (open points of the statement): any manual test by a person, screen readers (NVDA, JAWS, VoiceOver, TalkBack), tests with people
with disabilities, and criteria a machine cannot decide (F-15).

### Re-running

```
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
dotnet test --project tests/ContextIndex.Web.Tests -c Release --filter-class "ContextIndex.Web.Tests.AccessibilityMarkupTests"
```

Every axe run writes its findings (all impacts) to
`tests/ContextIndex.E2ETests/bin/<config>/net11.0/playwright-artifacts/axe/<lang>-<theme>-<view>.json`. A new serious or critical violation
fails the test unless `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json` lists it (rule, page, optional language, theme and
element) with a reason and a planned fix. Remove the entry in the change that fixes it.

### How to check accessibility yourself

**WCAG** (Web Content Accessibility Guidelines, W3C) is the international standard that makes software usable for people with low
vision, keyboard-only users, colour-blind users and screen-reader users; the Swiss standard eCH-0059 (version 3) is based on WCAG 2.1 AA,
which WCAG 2.2 AA (the target here) includes.
Checks anyone can do, without tools, on every page and dialog a change touches:

1. **Keyboard only:** Tab / Shift+Tab to move, Enter to open or activate, Escape to close dialogs, menus and side sheets (the focus returns
   to the control that opened them). A visible focus frame must always be shown, and the focus must never get stuck.
2. **Screen reader:** Windows Narrator (Ctrl+Win+Enter), macOS VoiceOver (Cmd+F5), Linux Orca. Every button, field and message is read
   out with a meaningful name; toasts and progress are announced.
3. **Zoom and reflow:** zoom to 200 % (Ctrl/Cmd and +) or make the window 320 px wide: nothing may disappear, be cut off or overlap, and
   the page must not scroll sideways (wide tables and code scroll in their own box).
4. **Automatic scan:** the free browser extension *axe DevTools*, "Scan all of my page" (the same engine as the automated tests).

**For developers:** run the commands under [Re-running](#re-running) (the `--filter-class` syntax of this repository). The reviewed
baseline `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json` lists the serious or critical axe violations accepted for now, each
with the rule, the page (route template or `*`), optionally the language and a part of the element's target selector, the reason and the
planned fix. Anything else fails the test; the change that fixes a baseline entry removes it, so the baseline only shrinks.

**Report problems:** GitHub issues in context-index/ContextIndex with the label `accessibility`. The public statement
(`docs-site/docs/about/accessibility.md`, section "Check accessibility yourself") has the same guide for users in all nine languages.

## WCAG 2.2 criteria (2026-12-11)

The six success criteria WCAG 2.2 added at levels A and AA (4.1.1 Parsing, which 2.2 removed, needs no check). axe checks 2.5.8 with
the tag `wcag22aa` (rule `target-size`) on every view of the audit; the others were checked in the source code.

| Criterion | Level | How it was checked | Result |
|---|---|---|---|
| 2.4.11 Focus Not Obscured (Minimum) | AA | Code review of every `position: sticky` / `fixed` element: `html` keeps `scroll-padding-top` (top bar + 12 px) and `scroll-padding-bottom` (104 px, the save bar) (`wwwroot/css/base.css`); sticky table headers stick inside their own horizontal scroll box only; toasts sit in a corner and leave the save controls free | pass |
| 2.5.7 Dragging Movements | AA | Code review of every drag interaction: the plugin package drop zone is also a file button; the dependency graph pans in a scroll box (scroll bars, keyboard); the graph canvas (Cytoscape) pans by dragging. Dragging a node only changes where it is drawn (remembered per view); no information or function depends on it, and selecting, expanding, zooming and fitting work by click and keyboard | fixed (F-25) |
| 2.5.8 Target Size (Minimum) | AA | axe `target-size` on every view; tokens: controls 32 / 40 / 44 px, checkbox, radio and switch labels at least 24 px high | fixed (F-22, F-23, F-24) |
| 3.2.6 Consistent Help | A | Code review: help (`HelpLink`) and the documentation (user menu) are in the persistent top bar of the shell, in the same order on every page; the sign-in pages offer no help mechanism | pass |
| 3.3.7 Redundant Entry | A | Code review of the multi-step forms: the first-run setup keeps entered values in its draft (`SetupDrafts`), the new-project steps keep them in the page; the only repeated entry is the new password's confirmation (security exception) | pass |
| 3.3.8 Accessible Authentication (Minimum) | AA | Code review of the sign-in pages: no cognitive function test (no CAPTCHA), no paste blocking, `autocomplete` `username`, `current-password`, `new-password`, `one-time-code`; passkeys and e-mail sign-in links | pass |

| ID | Page(s) | WCAG criterion | Severity | State | File |
|---|---|---|---|---|---|
| F-22 | every signed-in page (sidebar): "License" below the version link, 17.6 px high, 22.8 px apart | 2.5.8 Target Size | serious (axe) | fixed: 8 px between the lines of the instance card | `Components/Layout/InstanceCard.razor.css` |
| F-23 | `/explore/table` (Relationships tab, narrow table): evidence location links merged under the cell content (18.8 px high) and the entity links above them (20.3 px) | 2.5.8 Target Size | serious (axe) | fixed: merged location links and the entity link at the start of a cell are at least 24 px high | `wwwroot/css/tables.css` |
| F-24 | every page with an explanation (i): a 22 x 22 px button | 2.5.8 Target Size | moderate (axe passes it by spacing) | fixed: 24 x 24 px | `Components/UI/InfoHint.razor.css` |
| F-25 | graph explorer (`/graph/...`): moving the canvas needed dragging (zoom buttons zoomed on the middle) | 2.5.7 Dragging Movements | serious | fixed: with a selected node the zoom buttons bring it to the middle (click a node, then zoom) | `wwwroot/js/graph-explorer.js` |

## Second audit (2026-12-03)

The first run of the extended tests (light and dark theme, every tab, zoom, reduced motion, keyboard flows) had 19 failing test cases out
of 178. Eight of them were errors of the new tests (server-rendered account pages never become interactive). The other eleven showed
these product problems, all fixed:

| ID | Page(s) | WCAG criterion | Severity | State | File |
|---|---|---|---|---|---|
| F-16 | `/monitoring/system` (Processor tab), dark theme | 1.4.3 Contrast (Minimum) | serious (2.96-3.5:1) | fixed: the core index and clock use `--ci-text` | `Components/Shared/SystemMonitor/CoreGrid.razor.css` |
| F-17 | global search results, dark theme | 1.4.3 Contrast (Minimum) | serious (4.22:1) | fixed: highlighted words use `--ci-mark-text` | `Components/Shared/GlobalSearch.razor.css` |
| F-18 | `/explore/table` (Relationships tab) at 320 CSS px (+216 px) | 1.4.10 Reflow | serious | fixed: a `.ci-grid` column is never wider than its box | `wwwroot/css/utilities.css` |
| F-19 | `/release-notes` at 320 CSS px (+5-7 px) | 1.4.10 Reflow | moderate | fixed: below 400 px a long badge wraps | `Components/UI/Badge.razor.css` |
| F-20 | every page below 1024 px (also 200 % zoom): opening the menu left the focus on the page behind it, Tab walked behind the scrim | 2.4.3 Focus Order | serious | fixed: the page is inert while the menu is open, the focus moves into the menu and back | `Components/UI/AppShell.razor`, `wwwroot/js/ci.js` |
| F-21 | every settings page: after Save or Discard the focus was lost (the bar with the button leaves the page) | 2.4.3 Focus Order | serious | fixed: the focus goes back to the control used before | `Components/UI/SettingsSaveBar.razor.cs`, `wwwroot/js/ci.js` |

The only accepted axe violation is still the wordmark (A11Y-02, light theme, logotype exception).

## First audit (2026-11-28): axe-core numbers

Violations are counted as rule × page × language (an "instance"), with the number of elements ("nodes"). axe found no violation of impact
moderate or minor on any page.

| Rule | Impact | WCAG | Before: instances / nodes | After: instances / nodes | State |
|---|---|---|---|---|---|
| `aria-required-children` | critical | 1.3.1 | 6 / 10 | 0 / 0 | fixed (F-03) |
| `aria-valid-attr-value` | critical | 4.1.2 | 2 / 2 | 0 / 0 | fixed (F-04) |
| `nested-interactive` | serious | 4.1.2 | 2 / 30 | 0 / 0 | fixed (F-05) |
| `color-contrast` (CPU core tiles) | serious | 1.4.3 | 2 / 33 | 0 / 0 | fixed (F-06) |
| `link-in-text-block` | serious | 1.4.1 | 12 / 13 | 0 / 0 | fixed (F-07) |
| `aria-prohibited-attr` (toast region) | serious | 4.1.2 | 120 / 120 | 124 / 124 at the audit; 0 after the merge | fixed at the merge (A11Y-01), baseline entry removed |
| `color-contrast` (wordmark "Index") | serious | 1.4.3 | 120 / 120 | 124 / 124 | accepted, logo exception (A11Y-02) |
| **Total** | | | **264 / 328** (8 critical) | **248 / 248** (0 critical), all in the baseline | |

"Before" has 136 runs: `/ui-kit` did not finish in the first run (the gallery shows loading skeletons on purpose, so the "loaded" wait timed
out; the test no longer waits for it). The two baseline rules occur on every signed-in page (62 per language after, `/ui-kit` included);
excluding them, the interface went from **24 instances / 88 nodes** (8 critical) to **0**.

## Findings

Severity: the axe impact for automated findings; for manual findings the same scale (critical: blocks a task; serious: a WCAG A/AA failure
that makes a task hard; moderate / minor: an advisory or a small barrier).

| ID | Page(s) | WCAG criterion | Severity | State | File |
|---|---|---|---|---|---|
| A11Y-01 | every signed-in page | 4.1.2 Name, Role, Value | serious (axe); low impact: the toasts inside are announced | fixed (at the merge: `role="region"`) | `src/ContextIndex.Web/Components/UI/ToastHost.razor` |
| A11Y-02 | every signed-in page (sidebar) | 1.4.3 Contrast (Minimum) | n/a: logotype exception | accepted | `src/ContextIndex.Web/Components/UI/BrandWordmark.razor`, brand tokens |
| F-03 | `/monitoring/api`, `/monitoring/mcp`, `/reports` | 1.3.1 Info and Relationships | critical | fixed | `src/ContextIndex.Web/Components/Shared/BarList.razor` (+ `.razor.css`) |
| F-04 | `/admin/ai-models` | 4.1.2 Name, Role, Value | critical | fixed | `src/ContextIndex.Web/Components/Shared/Chat/GpuAccelerationStatus.razor` |
| F-05 | `/admin/observability` | 4.1.2 Name, Role, Value | serious | fixed | `src/ContextIndex.Web/Components/Pages/Admin/ObservabilityPage.razor` (+ `.razor.css`), capture regions in `tools/showcase/Docs/DocsPartC.Observability.cs` |
| F-06 | `/monitoring/system` | 1.4.3 Contrast (Minimum) | serious | fixed | `src/ContextIndex.Web/Components/Shared/SystemMonitor/CoreGrid.razor.css` |
| F-07 | `/admin/logs`, `/admin/plugins`, `/admin/settings`, `/admin/users`, `/chat`, `/developers` | 1.4.1 Use of Color | serious | fixed | `src/ContextIndex.Web/wwwroot/css/utilities.css`, `src/ContextIndex.Web/Components/Pages/Chat/ChatPage.razor` |
| F-08 | every page (16 components: store cards and thumbnails, disclosures, info hints, global search box, graph links and canvas, error summary, chat reasoning, plugin upload drops, current sidebar entry) | 2.4.7 Focus Visible, 1.4.11 Non-text Contrast | serious | fixed | `src/ContextIndex.Web/wwwroot/css/tokens.css` (`--ci-border-focus` #8FA3C0 → #6B7F9E) |
| F-09 | `/admin/plugins` at 320 CSS px (+43 px in English, +22 px in Arabic) | 1.4.10 Reflow | serious | fixed | `src/ContextIndex.Web/Components/UI/StatusChip.razor.css` |
| F-10 | all | all | n/a (method gap) | **open** | no screen reader or user test yet |
| F-11 | first-run, second sign-in step, consent, reset and plugin pages | all | n/a (coverage gap) | closed (second audit) | `tests/ContextIndex.E2ETests/Tests/AccessibilityAccountTests.cs` |
| F-12 | Dark Mode plugin theme (focus ring, control borders) | 1.4.11, 2.4.7 | serious | fixed | Dark Mode plugin tokens (premium repository) and the stand-in `tools/showcase/Docs/DocsDarkModePlugin.cs` |
| F-13 | every form with a hint | 3.3.2 Labels or Instructions | minor (advisory) | open | `src/ContextIndex.Web/Components/UI/TextField.razor` (and Select, NumberField): when an error is shown, the hint is replaced by it, so the instruction disappears while the user corrects the field |
| F-14 | every page | 2.4.3 Focus Order (informative) | none | by design | `src/ContextIndex.Web/Components/Routes.razor`: `FocusOnNavigate` puts the focus on the `h1` after each navigation (screen readers announce the page), unless the focus is already in the side navigation or on a page tab; the skip link is the first Tab stop from the top of the document |

### Details of the fixed findings

- **F-03** `BarList` rendered `role="list"` around its "No data." paragraph and its "n more" note: a list with no list items (critical) and
  children that are not list items. The list now holds its items only; the empty state is a plain paragraph and the note sits after the list.
- **F-04** The GPU platform info button had `aria-controls` pointing to a note that is only rendered when it is open (an id that is not in the
  document), and used `aria-pressed` for what is a disclosure. It now has `aria-expanded`, and `aria-controls` only while the note exists.
- **F-05** Each metric group of Observability had its checkbox inside the `<summary>` of a `<details>`: an interactive control nested in
  another one, announced as one button. The checkbox now sits above the disclosure, whose summary is the "n of m selected" count.
- **F-06** The index and the clock of a CPU core tile (10–10.5 px, `--ci-text-muted` / `--ci-text-dim`) reached 3.46–3.49:1 on the load
  tint. They use `--ci-text-2` now (≥ 6:1 on every tint).
- **F-07** Links inside sentences were told apart from the text only by colour (1.05:1 to 1.8:1 against the surrounding text). Links inside
  paragraphs, hints, callouts and field errors, and every `.ci-link`, are underlined now; navigation, menus, tabs, cards and buttons keep
  their look.
- **F-08** `--ci-border-focus` drew the focus ring of 16 components at 2.19–2.57:1. #6B7F9E reaches 3.46:1 on `--ci-surface-3` and 4.07:1 on
  `--ci-surface`; it is also the 1 px outline of the current sidebar entry, which gets slightly darker.
- **F-09** A status chip never wrapped (`white-space: nowrap`): "Enabled for approved assemblies" in the Plugin loading section widened the
  plugin page at 320 CSS px. The chip's text wraps now when its box is narrower; the icon stays with it.
- **F-12** The dark theme's `--ci-border-focus` (#2B3C55 in the stand-in) reached 1.43-1.75:1 and `--ci-control-border` (#5D6880) 2.85:1
  on `--ci-track` and 2.93:1 on `--ci-surface-3`. axe cannot see either; calculated from the tokens. #647BA3 reaches at least 3.72:1 and
  #626E87 at least 3.11:1 on every opaque dark background, in the Dark Mode plugin (premium repository) and in the stand-in;
  `AccessibilityMarkupTests` holds the stand-in.

### Open findings

| ID | WCAG criterion | Why it is open | Planned fix |
|---|---|---|---|
| F-10 | all | No manual test by a person; needs people and assistive technology. | NVDA + Firefox, JAWS + Chrome, VoiceOver + Safari (macOS, iOS), TalkBack + Chrome before the first public release; Arabic with NVDA. |
| F-13 | 3.3.2 (advisory) | A hint is replaced by the error message while the user corrects the field (`TextField`, `Select`, `NumberField`). | Keep the hint and add the error below it, both in `aria-describedby`. |
| F-15 | 1.4.12, 1.4.13, 2.2.x, 2.1.1 and others | Not systematically tested: text spacing, content on hover or focus, time limits, wording of text alternatives, headings and error suggestions, text-only enlargement, keyboard operation outside the main flows (for example the graph canvas). | Part of the manual test (F-10). |

F-11 (pages that need other fixtures) is closed: `AccessibilityAccountTests` audits them.

## Manual checks

None by a person. Keyboard, zoom and reduced-motion behaviour is checked by the browser tests above; right-to-left, landmarks, names and
live regions by those tests and the code review of the shared components:

- **Skip link and landmarks:** `<a class="ci-skip-link" href="#ci-main">` first in the document, `aside#ci-sidebar`, `nav` in the sidebar,
  `role="search"` around the global search, `main#ci-main` (`tabindex="-1"`).
- **Icon-only buttons:** `Button IconOnly` requires `AriaLabel`.
- **Form labels and errors:** the form components render labels; hints and errors are linked with `aria-describedby`, invalid fields get
  `aria-invalid="true"`; ErrorSummary links to the fields.
- **Live regions:** ToastHost `role="status"` / `role="alert"`; global search, notification bell, indexing pages, chat and model downloads
  announce through `aria-live`; ProgressBar is `role="progressbar"`.
- **RTL mirroring:** `css/rtl.css`; code, paths, numbers and chart plots stay left to right.

## Design token contrast

Light theme, `src/ContextIndex.Web/wwwroot/css/tokens.css`. Lowest ratio over the surfaces `surface`, `bg`, `sidebar`, `surface-2`,
`surface-3`, `hover`, `selected`, `inset` (and the matching `-soft` background for status texts); `AccessibilityMarkupTests` holds these.

| Token | Lowest ratio | On | Needs | |
|---|---|---|---|---|
| `--ci-text` | 15.65 | surface-3 | 4.5 | pass |
| `--ci-text-2` | 8.73 | surface-3 | 4.5 | pass |
| `--ci-text-muted` | 5.07 | surface-3 | 4.5 | pass |
| `--ci-text-dim` | 4.77 | surface-3 | 4.5 | pass |
| `--ci-accent-text` | 4.82 | surface-3 | 4.5 | pass |
| `--ci-accent-2-text` | 6.18 | surface-3 | 4.5 | pass |
| `--ci-success-text` | 5.23 | surface-3 | 4.5 | pass |
| `--ci-info-text` | 5.72 | surface-3 | 4.5 | pass |
| `--ci-warning-text` | 5.74 | surface-3 | 4.5 | pass |
| `--ci-error-text` | 5.57 | surface-3 | 4.5 | pass |
| `--ci-line-number`, `--ci-code-comment` | 4.77 | surface-3 | 4.5 | pass |
| `--ci-code-string` (lowest syntax colour) | 4.57 | surface-3 | 4.5 | pass |
| `--ci-on-accent` on `--ci-accent` | 4.90 | accent | 4.5 | pass |
| `--ci-control-border` | 3.41 | surface-2 | 3 | pass |
| `--ci-accent` (focus outline, selected controls) | 4.41 | sidebar | 3 | pass |
| `--ci-border-focus` before | 2.19 | surface-3 | 3 | **fail** (F-08) |
| `--ci-border-focus` after (#6B7F9E) | 3.46 | surface-3 | 3 | pass |
| `--ci-chart-1` / `-2` / `-3` / `-4` on surface | 3.30 / 4.81 / 5.63 / 3.64 | surface | 3 | pass (charts also have a data table) |
| `--ci-border`, `--ci-border-strong`, `--ci-track` | 1.25 / 1.50 / 1.25 | surface | – | decorative (card edges, bar tracks); the information is in the text or the fill |

Dark theme, the stand-in of the Dark Mode plugin's tokens. Lowest ratio over every opaque background (surfaces, `track`, `hero-bg`,
`code-bg` and the `-soft` backgrounds); `AccessibilityMarkupTests` holds these.

| Token | Lowest ratio | On | Needs | |
|---|---|---|---|---|
| `--ci-border-focus` (#647BA3) | 3.72 | track | 3 | pass |
| `--ci-control-border` (#626E87) | 3.11 | track | 3 | pass |
| `--ci-control-border-hover` (#75819A) | 4.07 | track | 3 | pass |

## Not covered

- Third-party plugin pages and settings (the host frame is checked with the example stand-in), the Scalar API reference at `/api/docs`, the
  documentation website, the CLI and the MCP / HTTP interfaces.
- The seven UI languages other than English and Arabic (same pages and left-to-right layout).
- Passkey ceremonies in the audit (`SignInMethodTests` covers their function).
- Screen readers and user testing (F-10).
