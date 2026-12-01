<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Accessibility audit (WCAG 2.1 AA, eCH-0059)

Internal findings of the accessibility audit of the web interface. The public summary is the accessibility statement of the documentation
site (`docs-site/docs/about/accessibility.md`, "Accessibility statement"); keep both in step.

- **Date:** 2026-11-28, development version (branch `feature/accessibility-audit`, based on `main` at `287358517`).
- **Target:** WCAG 2.1 level AA, the level eCH-0059 version 3 (and EN 301 549) refers to.
- **Result:** **partially conforms.** No serious or critical axe-core violation is left that is not in the reviewed baseline; the open
  points are listed under [Open findings](#open-findings).
- **Scope:** every routable page of the application (60 signed in as an administrator, 5 anonymous), the main dialogs and popups, in English
  and Arabic (right to left), light theme. The dark theme is the Dark Mode plugin's (premium repository); the end-to-end host does not
  install it, so it was not audited (see [Not covered](#not-covered)).

## Method

| Part | Tool | What |
|---|---|---|
| Automated rules | axe-core 4.13 (`Deque.AxeCore.Playwright` 4.13.0) in Chromium through Playwright | Rule tags `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa` on 65 pages and 5 popups × 2 languages = 140 runs |
| Automated browser checks | `AccessibilityTests` (Playwright) | `lang` / `dir` on every page; skip link is the first Tab stop and moves the focus to `#ci-main`; one `main`, one `h1`, a navigation landmark; the first 40 Tab stops show a focus indicator and never get stuck; Escape closes dialogs, side sheets, the global search and the user menu, and the focus returns to the opener; no horizontal page scroll at 320 CSS px on 14 representative pages |
| Design tokens | `AccessibilityMarkupTests` (component tests) | contrast of every text token on every surface (4.5:1), control borders, the focus indicator and the accent (3:1) |
| Manual review | code review | shared components (Dialog, Drawer, Menu, TextField, Select, NumberField, Checkbox, PathInput, RadioCards, SegmentedControl, ToastHost, ProgressBar, BarChart, BarList, DataTable, StatusChip, GlobalSearch, NotificationBell), `css/rtl.css`, `css/tokens.css`, `Routes.razor` (FocusOnNavigate) |

Not done (stated as an open point in the statement): testing with screen readers (NVDA, JAWS, VoiceOver, TalkBack) and with people with
disabilities.

### Re-running

```
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.AccessibilityTests"
dotnet test --project tests/ContextIndex.Web.Tests -c Release --filter-class "ContextIndex.Web.Tests.AccessibilityMarkupTests"
```

Every axe run writes its findings (all impacts) to `tests/ContextIndex.E2ETests/bin/<config>/net11.0/playwright-artifacts/axe/<lang>-light-<page>.json`.
A new serious or critical violation fails the test unless `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json` lists it (rule, page,
optional language and element) with a reason and a planned fix. Remove the entry in the change that fixes it.

### How to check accessibility yourself

**WCAG** (Web Content Accessibility Guidelines, W3C) is the international standard that makes software usable for people with low
vision, keyboard-only users, colour-blind users and screen-reader users; the Swiss standard eCH-0059 (version 3) is based on WCAG 2.1 AA.
Checks anyone can do, without tools, on every page and dialog a change touches:

1. **Keyboard only:** Tab / Shift+Tab to move, Enter to open or activate, Escape to close dialogs, menus and side sheets (the focus returns
   to the control that opened them). A visible focus frame must always be shown, and the focus must never get stuck.
2. **Screen reader:** Windows Narrator (Ctrl+Win+Enter), macOS VoiceOver (Cmd+F5), Linux Orca. Every button, field and message is read
   out with a meaningful name; toasts and progress are announced.
3. **Zoom and reflow:** zoom to 200 % (Ctrl/Cmd and +) or make the window 320 px wide: nothing may disappear, be cut off or overlap, and
   the page must not scroll sideways (wide tables and code scroll in their own box).
4. **Automatic scan:** the free browser extension *axe DevTools*, "Scan all of my page" (the same engine as `AccessibilityTests`).

**For developers:** run the commands under [Re-running](#re-running) (the `--filter-class` syntax of this repository). The reviewed
baseline `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json` lists the serious or critical axe violations accepted for now, each
with the rule, the page (route template or `*`), optionally the language and a part of the element's target selector, the reason and the
planned fix. Anything else fails the test; the change that fixes a baseline entry removes it, so the baseline only shrinks.

**Report problems:** GitHub issues in context-index/ContextIndex with the label `accessibility`. The public statement
(`docs-site/docs/about/accessibility.md`, section "Check accessibility yourself") has the same guide for users in all nine languages.

## axe-core numbers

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
| F-11 | `/account/setup`, `/account/setup/*`, `/account/two-factor`, `/account/two-factor/setup`, `/account/recovery-codes`, `/account/consent`, `/account/reset-password`, `/plugins/{id}/{page}` | all | n/a (coverage gap) | **open** | `tests/ContextIndex.E2ETests/Tests/AccessibilityTests.cs` (needs a first-run fixture, a second factor, a reset token or a plugin page) |
| F-12 | Dark Mode plugin theme | 1.4.3, 1.4.11 | not audited | **open** (out of scope) | premium repository (its `--ci-border-focus` must meet 3:1 on its surfaces as well) |
| F-13 | every form with a hint | 3.3.2 Labels or Instructions | minor (advisory) | open | `src/ContextIndex.Web/Components/UI/TextField.razor` (and Select, NumberField): when an error is shown, the hint is replaced by it, so the instruction disappears while the user corrects the field |
| F-14 | every page | 2.4.3 Focus Order (informative) | none | by design | `src/ContextIndex.Web/Components/Routes.razor`: `FocusOnNavigate` puts the focus on the `h1` after each navigation (screen readers announce the page); the skip link is the first Tab stop from the top of the document |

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

### Open findings

| ID | Why it is open | Planned fix |
|---|---|---|
| F-10 | Needs people and assistive technology. | NVDA + Firefox, JAWS + Chrome, VoiceOver + Safari (macOS, iOS), TalkBack + Chrome before the first public release; Arabic with NVDA. |
| F-11 | Needs other fixtures. | A first-run fixture for setup, a user with an authenticator for the second step, a reset token, and a test plugin page. |
| F-12 | The theme lives in the premium repository. | Run `AccessibilityTests` with the Dark Mode plugin installed; check its tokens with the same contrast rules. |
| F-13 | Advisory, not a failure (the label stays). | Keep the hint and add the error below it, both in `aria-describedby`. |

## Manual checks per page

A: checked automatically in the browser (`AccessibilityTests`); R: reviewed through the shared shell and components (the same AppShell,
TopBar, SideNav, Dialog, Drawer, Menu and form components on every page) without a page-specific browser check. "0 new" means no serious or
critical axe violation outside the baseline; "A11Y-01, A11Y-02" were the two baseline entries at the audit (A11Y-01 was fixed when the branch was merged: `role="region"` on the toast region, its baseline entry removed).

Checks that hold for every page (shared shell, reviewed and tested on the representative pages):

- **Skip link and landmarks:** `<a class="ci-skip-link" href="#ci-main">` first in the document, `aside#ci-sidebar` (complementary, named),
  `nav` in the sidebar, `role="search"` around the global search, `main#ci-main` (`tabindex="-1"` so the skip link moves the focus).
- **Icon-only buttons:** `Button IconOnly` requires `AriaLabel`; axe `button-name` found no violation on any page.
- **Form labels and errors:** TextField, Select, NumberField, PathInput, SearchField render a `<label for>`; Checkbox and RadioCards wrap the
  input in a label; hints and errors are linked with `aria-describedby`, invalid fields get `aria-invalid="true"`; ErrorSummary links to
  the fields. axe `label` found no violation.
- **Live regions:** ToastHost `role="status"` (polite) and `role="alert"` (assertive, errors stay until dismissed); the global search,
  the notification bell, the indexing page, the index run page, the chat and the model downloads announce through `aria-live` regions;
  ProgressBar is `role="progressbar"` with `aria-valuenow` / `aria-valuetext`.
- **Contrast of the design tokens:** see [below](#design-token-contrast).
- **Reflow and zoom:** 320 CSS px checked on 14 pages in English and Arabic (A); 200 % zoom of a 1280 px window is a 640 px viewport, covered
  by the existing responsive tests (`ResponsiveTableTests`, `TopBarLayoutTests`, `LanguageTests` at 390 px).
- **RTL mirroring:** `css/rtl.css` mirrors directional icons, the drawer and the switch, keeps code, paths, numbers and chart plots left to
  right; `LanguageTests.Arabic_is_laid_out_right_to_left` checks the sidebar side, the mirrored collapse icon and the drawer; axe ran on every
  page in Arabic.
- **`lang` and `dir`:** `<html lang dir>` from the UI culture, asserted on every audited page in both languages (A); the wordmark has
  `lang="en" dir="ltr"`.

| Page | axe en (after) | axe ar (after) | Fixed in this audit | Keyboard | Reflow 320 px | lang / dir |
|---|---|---|---|---|---|---|
| `/` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | Tab walk (A), skip link (A) | A | A (en, ar) |
| `/search` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/search?q=orders` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | Tab walk (A) | A | A (en, ar) |
| `/documents/{document}` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/explore` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/explore?q=Orders` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/explore/entity?key={entity}` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/explore/table?name=sales.Orders` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/explore/hierarchy?project=shop` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/impact?key={entity}` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/graph` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/graph/architecture` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/graph/files?project=shop` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/graph/knowledge?focus=table%3Asales.orders` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/graph/cross-project` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/projects` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | A | A (en, ar) |
| `/projects/new` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/projects/shop` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | A | A (en, ar) |
| `/projects/shop/features` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/projects/shop/statistics` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/indexing` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | A | A (en, ar) |
| `/indexing/runs/{run}` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/reports` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | aria-required-children | shell + components (R) | R | A (en, ar) |
| `/developers` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | link-in-text-block | shell + components (R) | R | A (en, ar) |
| `/chat` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | link-in-text-block | shell + components (R) | A | A (en, ar) |
| `/support` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/release-notes` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/license` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/account/api-keys` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/account/profile` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | A | A (en, ar) |
| `/account/notifications` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/account/usage` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/settings` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | link-in-text-block | Tab walk (A), skip link (A) | A | A (en, ar) |
| `/admin/database` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/database-connections` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/models` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | A | A (en, ar) |
| `/admin/ai-models` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | aria-valid-attr-value | shell + components (R) | A | A (en, ar) |
| `/admin/ai-models/events` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/users` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | link-in-text-block | shell + components (R) | A | A (en, ar) |
| `/admin/sign-in` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/plugins` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | link-in-text-block, reflow (status chip) | shell + components (R) | A | A (en, ar) |
| `/admin/plugins/store` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/audit` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | A | A (en, ar) |
| `/admin/logs` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | link-in-text-block | shell + components (R) | R | A (en, ar) |
| `/admin/diagnostics` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/notifications` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/observability` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | nested-interactive | shell + components (R) | R | A (en, ar) |
| `/admin/oauth-clients` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/updates` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/usage-statistics` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/admin/monitoring` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/operations` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/monitoring/system` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | color-contrast | shell + components (R) | A | A (en, ar) |
| `/monitoring/api` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | aria-required-children | shell + components (R) | R | A (en, ar) |
| `/monitoring/mcp` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | aria-required-children | shell + components (R) | R | A (en, ar) |
| `/monitoring/search` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/monitoring/models` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/monitoring/chat` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/monitoring/tokens` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | shell + components (R) | R | A (en, ar) |
| `/ui-kit` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - (before: not run, skeletons) | shell + components (R) | R | A (en, ar) |
| `/account/login` | 0 new | 0 new | - | shell + components (R) | R | A (en, ar) |
| `/account/forgot-password` | 0 new | 0 new | - | shell + components (R) | R | A (en, ar) |
| `/account/recover` | 0 new | 0 new | - | shell + components (R) | R | A (en, ar) |
| `/account/sign-in-link` | 0 new | 0 new | - | shell + components (R) | R | A (en, ar) |
| `/error` | 0 new | 0 new | - | shell + components (R) | R | A (en, ar) |
| `dialog:user` | 0 new | 0 new | - | Esc + focus return (A) | n/a | n/a |
| `dialog:embedding-profile` | 0 new | 0 new | - | Esc + focus return (A) | n/a | n/a |
| `drawer:notifications` | 0 new | 0 new | - | Esc + focus return (A) | n/a | n/a |
| `popup:global-search` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | Esc + focus return (A) | n/a | n/a |
| `popup:user-menu` | 0 new · A11Y-01, A11Y-02 | 0 new · A11Y-01, A11Y-02 | - | Esc + focus return (A) | n/a | n/a |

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

## Not covered

- The Dark Mode plugin theme (F-12), third-party plugin pages and settings, the Scalar API reference at `/api/docs`, the documentation
  website, the CLI and the MCP / HTTP interfaces.
- Pages that need another fixture (F-11).
- Screen readers and user testing (F-10).

## Files other branches are changing (not edited here)

These files were on the busy list of this ticket. Their findings are recorded here instead of being fixed:

| File | Finding |
|---|---|
| `src/ContextIndex.Web/Components/UI/ToastHost.razor` | A11Y-01: `aria-label` on a `<div>` without a role (fixed at the merge with `role="region"`). |
| `src/ContextIndex.Web/Resources/SharedResource*.resx` | No new UI strings were added, so no fix depended on them. A future fix of F-13 or a better disclosure label for the observability groups ("Show the parts") needs a new key. |
| `src/ContextIndex.Web/wwwroot/css/base.css` | `a { text-decoration: none }` is where links lose their underline; the in-text underline (F-07) is added in `utilities.css` instead. |
| `src/ContextIndex.Web/Components/Pages/Admin/PluginsPage.razor` and the plugin sections | Only affected through shared components (F-07, F-09); no page-specific finding. |
| `tools/media/**` catalog and registry files | Written by `media sync`; not committed in this branch (the coordinator's media sync after the merge regenerates them). |
