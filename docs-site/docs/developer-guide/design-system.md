---
title: "Design system"
description: "The web interface's building blocks: style sheets, themes, tokens, contrast, the component library, global search, actions and labels, validation, the Content-Security-Policy and the interface rules."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

The web interface (`src/ContextIndex.Web`) is a developer console built with plain CSS and Razor components, without a UI
framework. This page describes its building blocks and rules. The live reference is the administrator-only page **`/ui-kit`**, which
renders every component in the theme in effect (the light theme, or the plugin theme chosen in the theme switch).

## Files {#files}

| File | Purpose |
|---|---|
| `wwwroot/css/tokens.css` | Design tokens (`--ci-*` custom properties) of the light theme, ContextIndex's only theme (`:root`, `[data-theme="light"]`) |
| `wwwroot/css/fonts.css` | `@font-face` rules of the self-hosted fonts in `wwwroot/fonts` (SIL OFL 1.1, see [Localization: Fonts](./localization.md#fonts)) |
| `wwwroot/css/base.css` | Element defaults, focus ring, selection, scrollbars, reduced motion (animations end at once, transitions off), skip link |
| `wwwroot/css/layout.css` | The application shell (sidebar, drawer, top bar), page wrapper, page grids, sign-in card, print rules |
| `wwwroot/css/forms.css` | Fields, labels, inputs, selects, checkboxes and switches, radios, fieldsets, form grids |
| `wwwroot/css/utilities.css` | Small layout and text helpers (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted` …) and the graph explorer's Cytoscape rule |
| `wwwroot/css/tables.css` | [Responsive tables](#responsive-tables): column priorities (`ci-col-*`), merged values (`ci-merge-*`), cut-off values (`Truncated`) and row actions (`RowActions`), by the width of the table's box |
| `wwwroot/css/rtl.css` | What logical properties cannot express for right-to-left pages (see [Localization: Right-to-left](./localization.md#right-to-left-arabic)) |
| `wwwroot/css/motion.css` | The [motion catalogue](#motion): the fifteen loading animations, their reduced-motion versions and the off-screen pause |
| `wwwroot/js/theme-init.js` | Applies the theme before the first paint (`data-theme`, `data-ci-theme` on `<html>`: the stored choice, the dark plugin theme on a dark operating system, else light; the migration of the old dark choice), and `ci-rm` under `prefers-reduced-motion` |
| `wwwroot/js/motion.js` | Keeps `ci-rm` current, pauses animations that are off-screen (`data-offscreen`) or in a hidden tab (`ci-tab-hidden`), SMIL included |
| `wwwroot/js/ci.js` | ES module: theme, clipboard, `<dialog>` helpers, keyboard shortcuts, roving focus, listbox and palette helpers, graph panning |
| `wwwroot/js/graph-explorer.js` | The graph explorer |
| `wwwroot/js/api-docs-csp.js` | Gives the style elements that the API reference creates the page's nonce (see [Content-Security-Policy](#content-security-policy)) |
| `Components/UI/*` | The component library (namespace `ContextIndex.Web.Components.UI`) |
| `*.razor.css` | Component-scoped styles (CSS isolation). Pages wrap their markup in `<div class="ci-page">` so that `::deep` works. |

`Components/App.razor` loads `tokens.css`, `fonts.css`, `base.css`, `layout.css`, `forms.css` and `utilities.css` in this order, then
the bundled scoped styles (`ContextIndex.Web.styles.css`) and finally `rtl.css`.

## Themes {#themes}

ContextIndex has one theme of its own, the **light theme** (`tokens.css`). Every other theme is a plugin's
([Plugins](../administration/plugins), kind `theme`), for example the [Dark Mode](../plugins/dark-mode.mdx) plugin:
its colour tokens replace the light theme's on `<html data-ci-theme="<plugin id>/<theme id>">` (`/plugin-themes.css`, written by the
host), and `data-theme` is its base (`light` or `dark`). So every colour that differs between themes is a colour token, including the
parts of the composites (`glow-1`, `glow-2` of `--ci-glow`, `shadow-color` of `--ci-shadow-overlay`).

`App.razor` writes the plugin themes offered now on `<html>` (`data-ci-themes="<id>=<base> …"`, `data-ci-dark-theme`: the first one with
a dark base) and the meta colour scheme (`light`, or `light dark` with a dark plugin theme). `theme-init.js` applies, before the first
paint: the stored plugin theme (`localStorage` `ci-theme-plugin`, its base in `ci-theme`) while it is offered; else, without an explicit
choice, the dark plugin theme on a dark operating system; else the light theme, also on a dark operating system (no dark form controls or
scroll bars on light pages). A stored theme that is not offered stays stored. The dark theme of earlier versions (`ci-theme` `dark`
without a plugin theme) moves to the dark plugin theme, or to the light theme with a one-time notice (`ci-theme-notice`, the component
`ThemeNotice`). The theme switch (`ThemeToggle`) lists the light theme and the plugin themes and, without a dark plugin theme, *Dark
theme*, which opens `DarkModePluginDialog` (the plugin's entry in the plugin catalog for administrators); the sign-in pages' button
(`StaticThemeToggle`) exists only with a dark plugin theme.

Reduced motion (`prefers-reduced-motion`, `ci-rm`) and forced colours (`forced-colors: active`) apply in every theme.

## Tokens {#tokens}

| Group | Tokens |
|---|---|
| Surfaces | `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected`; borders `border`, `border-subtle`, `border-strong`, `border-focus`; `control-border` for form controls |
| Text | `text`, `text-strong`, `text-2`, `text-muted`, `text-dim` |
| Accent | `accent` (teal), `accent-2` (violet, used sparingly), `on-accent`, soft and border variants, `inverse-*` |
| Brand | Themed `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` (the light variant of the mark and wordmark; a dark theme sets the dark variant's colours) and the fixed palette `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`. Only the brand components use them. |
| Status | `success`, `info`, `warning`, `error`, each with `-text`, `-soft` and `-border` |
| Code and evidence | `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*` |
| Charts | `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis` |
| Type | `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk); sizes `text-xs` … `text-xl` |
| Effects | `grid-line`, `glow-1` and `glow-2` (the colours of `glow`), `hero-bg`, `hero-border`, `scrim`, `shadow-color` (of `shadow-overlay`), `scrollbar` |
| Spacing, radius, motion | `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease`; `motion-shine` (the skeleton sheen, themed) and `motion-glow` (the strength of the long-task aura's glow) |
| Layout | `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h` (`-sm`, `-lg`) |

Use tokens, never literal colours, in component styles.

### Contrast (WCAG 2.2 AA) {#contrast}

Every text token is checked on every surface token (4.5:1), and non-text elements (control borders, focus ring, status and chart
marks) against the surfaces they sit on (3:1): 122 pairs, no failures. The lowest values:

| Theme | Text (at least 4.5) | Non-text (at least 3) |
|---|---|---|
| Light | `text-dim` / `line-number` on `surface-3`: 4.77 | `chart-1` on `surface`: 3.30 |

When a token changes, check the pairs again. A plugin theme is checked by its plugin (the Dark Mode plugin checks the same pairs).

## Brand {#brand}

The mark, the lockups and the icons are in `docs/brand` (its `README.md` is the brand guide: files, colours, wordmark, clear space and
minimum sizes). Use the files as they are; do not redraw, re-colour or re-proportion them. In the interface the brand colours are the
`--ci-brand-*` tokens, so the mark is the light variant in the light theme and the dark variant in a dark plugin theme. The wordmark is
Space Grotesk SemiBold, always Latin, also on Arabic pages.

The rasters the web app serves (`favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`,
`site.webmanifest` in `wwwroot`) are generated from `favicon.svg` and `app-icon.svg`: when a source changes, render them again at their
exact pixel sizes. The documentation site uses copies of the lockups in `docs-site/static/img/brand`.

## Components {#components}

| Group | Components |
|---|---|
| Shell | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (with `GlobalSearch`), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews`: a dot on the avatar and *New* at *Release notes* after an upgrade), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`, `MadeInSwitzerland`; `WhatsNewNotice` (`Components/Shared`, the one-time "ContextIndex was updated" notice above the toasts) |
| Brand | `BrandMark` (variants `Auto`, `Dark`, `Light`, `Mono` through `BrandTheme`), `BrandWordmark`, `BrandLogo` (the horizontal lockup), `AssistantMark` (the AI assistant's mark: the brand mark with a sparkle instead of the dot; `Simplified` for 20 px and below, `Active` pulses the sparkle, not with reduced motion; the line icon `Icons.Assistant` for navigation) |
| Primitives | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (meters: usage, quality, memory), `Tooltip`, `InfoHint` (an (i) button with a popover: reasons and explanations that would otherwise be a paragraph per row), `Disclosure` (a closed-until-asked section: card details, "Show all devices"), `Highlight` |
| Motion | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` - see [Motion](#motion) |
| Inputs | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (also as a switch), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Data | `DataTable` with `SortHeader` and `Pagination` (10/25/50), `RowActions`/`RowAction` and `Truncated` ([responsive tables](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Code and evidence | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Graph | `DependencyGraph`: node buttons over SVG edges, certainty styles (verified, documented, inferred, unknown), zoom, fit and pan, a list fallback below 720 px |
| Overlays and feedback | `Dialog` (native `<dialog>`; sizes `Small`, `Medium`, `Large` and `Wide`, a nearly full-viewport master-detail dialog whose panes scroll on their own, full screen below 900 px), `ConfirmService` with `ConfirmHost`, `ToastService` with `ToastHost`, `Drawer`, `Menu`/`MenuItem` |
| Validation | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, field `Error` with `Id` |
| AI chat (`Components/Shared/Chat`) | `ChatAnswer`, `ChatSources`, `ChatOptionRow`, `ChatUsageView`, `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges`, `ChatThinkToggle`, `ChatThinkHint`, `ChatModelChip`, `ChatModelPicker` (an ARIA listbox with arrows, Home/End, type-ahead and `aria-activedescendant`, a bottom sheet below 720 px), `ModelCapabilityIcons`, `HfHitCard`, `HfDetailsPane` |
| States | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Live data | `PageVisibility` (the Page Visibility API through `ci.visibility`) and `Poller` (interval refresh that pauses while the tab is hidden and refreshes once when it becomes visible again) |

Never open a dialog on top of another: show the next step inside it.

### Charts {#charts}

- `LineChart` draws up to four time series in plain SVG: chart colours 1-4 plus distinct dash patterns (never colour alone), an
  optional threshold line, a legend with the latest values, `role="img"` with a summary (minimum, average, maximum and latest value
  per series) and a visually hidden data table (at most 48 evenly spaced rows, always including the latest sample). Samples further
  apart than `MaxGap` are not connected, so missing data shows as a gap. `Fill` shades the area below each line, `Stacked` draws each
  series on top of the previous ones, and `ShowTable` shows the data as a visible, scrollable table instead of the plot. `Resolution`
  names what one point is ("Hourly averages"). Hover columns (60 per chart) show the values of their time slice, with minimum, maximum
  and 95th percentile when `ChartPoint` carries them; series above 1,200 points are thinned per pixel column (first, lowest, highest
  and last point kept).
- Hidden chart tables sit inside a `visually-hidden` wrapper: tables ignore width and overflow and would otherwise widen the page on
  phones.
- `StackedBar` shows parts of a whole on one bar, with a legend that repeats every part as text (tones 2 and 4 are hatched).
- `TimeRangePicker` (`Components/Shared`) is the time filter of every monitoring page: presets from 1 hour to 1 year (presets longer
  than `MaxDays`, the retention of the page's data, are disabled with the reason as their title; optionally *Live*) and *Custom*
  with two `datetime-local` fields limited to the retention. Pages keep the `TimeRangeSelection` in the URL query and navigate with
  `replace: true`.

The monitoring components live in `Components/Shared`: `SystemIndicator` and `NotificationBell` (top bar), `RequestAnalyticsView`,
the System monitor panels in `Components/Shared/SystemMonitor` and the `MonitoringUi` formatting helpers.

## Global search {#global-search}

The field in the top bar (`Components/Shared/GlobalSearch`) searches everything the signed-in user may see. Ctrl+K or ⌘K (or `/` on
pages without their own search field) focuses it.

- **Pattern.** An ARIA combobox (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`) with a listbox of `role="group"` sections and `role="option"` rows. The focus stays in the field: ↑ and ↓
  move the active option (wrapping), Enter opens it, Tab and Shift+Tab move to the first option of the next or previous group, Escape
  closes (or returns from a single group to all results). Enter without an active option, and the last option *See all results for
  "…"*, open the search page with the query. A polite live region announces the number of results once all groups have answered.
  `ci.js` (`ci.palette`) suppresses the browser's default actions of these keys, closes on a click or focus outside, scrolls the
  active option into view and stores recent searches and opened items per user in `localStorage` (`ci-gs-recent:<user>`, six each).
- **Groups** (`ContextIndex.Web.QuickSearch`), each authorized like the page it opens: *Pages and settings* (labels matched in the UI
  language and in English; administrator entries for administrators only), *Actions*, *Projects*, *Code and docs* (keyword search
  over the readable projects), *Entities and symbols*, *Chat conversations* (the user's own, by title and questions, never answers),
  *Logs* (indexing log entries of the readable projects: diagnostics of the most recent 5,000 entries and the errors of the most recent
  500 runs, by message, file, stage or component; server paths redacted and not searchable for projects the user cannot manage; an
  entry opens its run's log filtered to its file), *API keys*, *Models* (administrators: every installed chat and embedding model;
  other signed-in users: only the chat models they may choose in the chat, by display name, while the chat is enabled), and for
  administrators *Plugins* (only plugins in effect from an approved, unchanged package), *Users*, *OAuth clients* and *Audit log* (the
  most recent 5,000 entries). All rules are checked by `QuickSearchService` on the server, not by the component. At most five items
  per group; *Show all in …* lists one group with up to 25.
- **Performance.** Pages, settings and actions are matched in memory at once. After a 150 ms pause the database groups run off the
  circuit (`CircuitWork`) and appear as they answer; every keystroke cancels the previous query. `QuickSearchPerformanceTests`
  measures each group.
- **Layout.** The results open below the field, at least 600 px wide; below 720 px the field and the results become a full-screen
  sheet. Titles take the direction of their text (`dir="auto"`); paths and code lines stay left-to-right in Arabic. Matches are marked
  with `Highlight`.

## Motion {#motion}

Fifteen animations, each with **one fixed meaning**: the same thing always moves the same way, and nothing else moves. They are built from
the real mark geometry (`docs/brand/README.md` in the repository: the 64-unit grid, the simplified favicon geometry at 32 px and below) and the tokens,
in plain CSS and SVG (SMIL only for `Orbit` and `SparkMorph`), in `wwwroot/css/motion.css`, used only through their components
(`Components/UI`). The administrator page `/ui-kit` shows every one, live and reduced, in the theme in effect.

| # | Component | Meaning | Where |
|---|---|---|---|
| A1 | `IndexScan` | Generic loading: the index lines draw in | Page and section loading (`Block`), the first load after sign-in (`Routes` *Authorizing*), more lines of a document, a download being verified |
| A2 | `FrameSweep` | Busy button / short inline wait | `Button Loading` (mono, in the button's colour; also the log e-mail, exports and sign-in methods), the submit button of the static account pages after a post (sign-in, two-factor, sign-in link, recovery, setup: `js/motion.js` copies the layout's `#ci-busy-mark`), path checks, the global search's *Searching*, the chat's queue, model load and tool lookups, the reconnection dialog |
| A3 | `Breathe` | Live / healthy | System monitor live view, the Logs live tail, Observability *Exporting*, a project in watch mode (*Watching for changes*), the remote MCP endpoint (*Listening for MCP clients*) |
| A4 | `Orbit` | Background activity | `StatusChip Running` (indexing runs, also scheduled ones; model instances loading) |
| A5 | `SparkMorph` | An answer starts | The avatar of the answer being written: the brand dot turns into the assistant's sparkle, then pulses |
| A6 | `Assemble` | App start | The first-run setup while the server restarts with the chosen database |
| B1 | `ThinkingShimmer` | The model reasons | The chat's *Thinking* phase and the open reasoning panel; the current step of a model load |
| B2 | `SourcesFlyIn` | Retrieval | The chat's search phases (*Searching the indexed sources*, *Searching the web*, *Reading n sources*): one card per retrieved source, played once |
| B3 | `Constellation` | A graph is computed | Knowledge explorer search, impact analysis, an entity's trace, impact and diagram, the graph explorer |
| B4 | `StreamCaret` + `StreamText` | Streaming | The answer being written: a glowing caret, and the words since the last update fade in |
| B5 | `Skeleton` | Data loading | Tables (`DataTable`), reports, analytics and monitoring pages, usage and statistics, the audit log |
| B6 | `TypingIndicator` | The model writes | The chat's phase line before the first words, the conversation list (*Answering…*), the model chip under the input, the current step of a load |
| B7 | `ModelWarmupMeter` | A local model loads | The waiting answer and the model card (compact row): one cell per layer, GPU or CPU, from the load's real placement |
| B8 | `LogoProgress` | Determinate progress | Model and update downloads, plugin uploads, indexing runs, embeddings, a model load until its placement is known |
| B9 | `AuraBorder` | A long task | An answer that uses project tools, after 8 s; one at a time (the costliest) |

- **Words, never motion alone.** Loading states are status regions with their text (visible or for screen readers: `IndexScan`,
  `Constellation`, `Assemble`, `Skeleton`, the status line of `SourcesFlyIn`); progress is `role="progressbar"` with `aria-valuenow` and an
  `aria-valuetext` with the same words (`LogoProgress`, `ModelWarmupMeter`); `ThinkingShimmer` is real text; the marks themselves are
  `aria-hidden`. A busy `Button` keeps `aria-busy` and `disabled`; a streaming answer keeps `aria-busy`. The CPU cells of the warm-up meter
  are hatched and the legend names both devices.
- **Reduced motion.** Under `prefers-reduced-motion` (`html.ci-rm`, set before the first paint) and inside any `.is-reduced` (every
  component has `Reduced`): A1 a slow brightness wave, A2 the static mark, A3 the dot dims and returns, A4 the dot stays home, A5 and A6
  the finished mark, B1 plain text, B2 the cards simply appear, B3 the graph fully drawn, B4 a still caret, B5 and B6 still lines, B7 no
  flash, B8 no easing (progress keeps updating), B9 a still ring without the glow. Without scripts, `base.css` stops all animation under
  the media query (animations end at once and transitions are turned off: `transition-duration: 0s`, not a very short duration,
  so a style change shows in the same frame).
- **Performance.** Transform and opacity where the effect allows (the sheen, the cards, the dot); the stroke animations repaint a few SVG
  paths; B9 repaints a ring and a blurred glow every frame and is limited to one long task. No animation changes layout (the aura is drawn
  outside the content box, the model card's row keeps its height). `js/motion.js` marks off-screen `.ci-motion` roots (IntersectionObserver)
  and the hidden tab: their CSS animations pause and SMIL timelines are paused. Looping parts of one animation share one period (staggered
  delays inside the same period), so they never drift apart; progress follows real values, never a demo loop.
- **Right to left.** The marks are never mirrored; the shimmer and the skeleton sheen run in the reading direction, the constellation is
  mirrored, source line ranges stay left to right.
- **Brand.** Moving parts of the mark is an accepted exception for loading states only (`docs/brand/README.md`, "Loading animations");
  the static logo never animates.

## Actions and labels {#actions-and-labels}

Actions and information must never look alike:

- **Actions are buttons.** Anything that does something (saves, sets a default, opens a panel, navigates as a call to action) is a
  `Button` (with `Href` when it navigates). `Variant` gives the weight: primary for the main action, secondary for normal actions,
  ghost for low emphasis, danger for destructive ones. Toggle buttons set `Pressed` (`aria-pressed`, with a check mark or a changed
  icon in the on state, never colour alone).
- **Information is a badge.** `Badge` and `StatusChip` are never interactive: no click handler, no link, no tab stop. They label state
  next to the actions that change it (the default model shows a "Default" badge, every other model a "Set as default" button). Next to
  buttons, badges use the soft or outline variants.
- **Filter chips are filters only.** `FilterChip` is either a filter toggle (`Pressed`) or an applied filter with a remove button
  (`OnRemove`); a chip with neither throws. Do not style links or buttons as pills or tags.
- The AI chat's paragraph origin labels (`.ci-origin`) are information and never focusable; the citation markers in the text (`P1`,
  `W1`) are the links.

## Validation {#validation}

Every validation problem is shown where it is, and nothing relies on colour alone:

- **Field:** `TextField`, `NumberField`, `Select` and `PathInput` take `Error` (or an error `State`): error border, the message under the
  field with an icon, `aria-invalid="true"` and `aria-describedby` pointing at the message. Give validated fields a stable `Id`.
- **Section:** `Section ErrorCount="n"` draws the error border and a marker on the start edge (right in Arabic) and adds an "n
  problems" label to the heading (see [Localization: Counts and plurals](./localization.md#counts-and-plurals)).
- **Wizard:** `Stepper Invalid` marks steps with problems ("!" and "Needs attention" instead of the check mark).
- **Summary:** `ErrorSummary Issues=… Attempt=…` is an alert callout listing each problem as a button "Label: message" that scrolls to
  the field and focuses it (`ci.form.focusField`). When `Attempt` changes (a submit failed) the first problem's field receives the
  focus once.
- **Pages** derived from `AppComponentBase` get `ValidationAttempt`, `IssuesFor(new ValidationField(key, label, id), …)` (turns the
  service's validation keys into summary entries in form order), `IssuesOnlyFor` and `ErrorCountFor(keys)`.
- **Submit buttons stay enabled.** Instead of a disabled button with a reason somewhere else, the submit lists what is missing, marks
  it and moves the focus there. Required values are flagged after the first attempt; invalid values while typing.
- Colours: `error` for borders and markers (non-text 3:1: 8.3 dark, 4.7 light on `surface`), `error-text` for messages (9.4 dark, 5.9
  light on `error-soft`).

## Reconnection {#reconnection}

When the live connection to the server (the Blazor circuit) drops, `Components/Layout/ReconnectModal.razor` shows a modal dialog
instead of the framework's default one, which ignored the theme (a white box with the dark theme's light text).

- **Works without the server.** `App.razor` renders it statically into every page, outside the interactive tree: the texts of every
  state are in the markup in the UI language, the countdown as one pattern per plural category (`data-retrying`), and the colours are
  theme tokens, so it follows `data-theme`, also after a theme change while the server cannot be reached.
- **States.** `wwwroot/js/reconnect.js` follows the `components-reconnect-state-changed` events of `blazor.web.js`: reconnecting (A2
  `FrameSweep`), the countdown to the next attempt (the plural rules of `PluralRules`, mirrored in the script), *Server unavailable*
  with **Retry** and **Reload page** once the framework gives up, *Session paused* with **Resume**; a circuit the server no longer has
  reloads the page.
- **Accessibility.** A native `<dialog>` opened with `showModal()` (the page behind it is inert), named by its title and described by
  its message. Each state is announced once in a polite live region (the countdown is not), the focus moves to the main action, Escape
  does not close it while the connection is down, and logical properties mirror it in Arabic.
- **Tests.** `ReconnectModalTests` (bUnit: the texts in all nine languages, the countdown forms against the server's plural
  formatting) and `ReconnectDialogTests` (E2E: the browser refuses the circuit's connections; contrast in the light theme, English and
  Arabic, the failed state and the recovery).

## Content-Security-Policy {#content-security-policy}

Every page of the application is served with a Content-Security-Policy and a per-response nonce
(`src/ContextIndex.Web/Security/ContentSecurityPolicy.cs`):

```text
default-src 'self'; script-src 'self' 'nonce-…';
style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-…'; style-src-attr 'unsafe-inline';
img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://<host> wss://<host>; frame-ancestors 'none'; base-uri 'self';
form-action 'self' <form targets>; object-src 'none'
```

What this means for components:

- **Scripts**: files under `wwwroot/js`, or inline scripts that carry the nonce (`ContentSecurityPolicy.Nonce(HttpContext)`): the Blazor
  import map, the API reference page and the setup page do. There is no `'unsafe-inline'` for scripts; any other inline script or
  event-handler attribute is blocked.
- **Style elements**: style sheets of this origin, inline `<style>` elements **with the nonce**, and nothing else. The reconnection dialog is the application's own ([Reconnection](#reconnection)), so
  Blazor never inserts the inline style sheet of its default dialog. The API reference (Scalar) gives the style
  elements it creates the nonce through `<meta property="csp-nonce">` and `js/api-docs-csp.js`. Injected `<style>` elements without
  the nonce are blocked.
- **Style attributes** stay allowed (`style-src-attr 'unsafe-inline'`): components set dynamic widths, heights, colours and positions
  (progress bars, meters, charts, the graph explorer) with `style="…"`. Markup that users or documents provide is sanitized before it
  is rendered (no style attributes; `SafeMarkdown`, `ChatMarkdown`).
- `style-src 'self' 'unsafe-inline'` is only the fallback for browsers without `style-src-elem` and `style-src-attr` (Chromium before
  75, Firefox before 108, Safari before 15.4).
- `form-action` also lists the OIDC authority and an OAuth client's redirect origin where needed; `connect-src` allows the circuit's
  WebSocket on the request's host.

The HTML reports have their own, stricter policies: the summary report (`ReportService.HtmlContentSecurityPolicy`) and the diagnostics
report (`DiagnosticsHtmlReport.ContentSecurityPolicy`) allow only their own style sheet by its hash
(`ContentSecurityPolicyHash.Sha256`, computed over the text with LF line endings), `img-src data:` and nothing else, and are served
with `sandbox` (no scripts, no same-origin access).

## Rules {#rules}

- **Real data only.** Components never show sample values; features the backend does not have are hidden or disabled with an
  explanation.
- **Never colour alone.** Status, certainty and validation use an icon and text besides the colour.
- **Keyboard.** Every action is reachable by keyboard; composite widgets (segmented controls, tabs, menus) use roving focus with the
  arrow keys; Ctrl/⌘+K opens the global search, `/` focuses the page's own search field (else the global search); dialogs trap focus
  and return it on close.
- **Names.** Icon-only buttons require `AriaLabel` (the component throws otherwise); copy buttons name what they copy.
- **Live regions.** Toasts use a polite status region (errors: an assertive alert region, kept until dismissed); long-running work shows
  determinate progress when it is measurable (`LogoProgress`), loading states their animation with words ([Motion](#motion)).
- **Page titles.** A page sets its browser tab title with `<BrandedPageTitle>…</BrandedPageTitle>`, never with `PageTitle` directly:
  the component appends `· ContextIndex`, or the product name of a branding plugin (white label). A test fails on any other
  `PageTitle`.
- **Secrets and paths.** Secrets are shown once (API key creation) and never again; server paths are shown only to administrators.
- **Localization.** All text comes from the resource files; the completeness test fails on hard-coded English in markup (see
  [Localization](./localization.md)).
- **Right-to-left.** Logical properties only; directional icons mirror automatically; code, paths, identifiers and table numbers stay
  left-to-right (see [Localization: Right-to-left](./localization.md#right-to-left-arabic)).
- **Responsive.** The sidebar becomes a drawer below 1024 px; pages must not scroll horizontally at 390 px. Tables fit the box they
  are in from 1200 px on ([responsive tables](#responsive-tables)); scrolling inside a table's own region is the last resort on
  phones.
- **Full-bleed pages.** A page whose root has `ci-page-fullbleed` (the AI chat) fills the content area below the top bar without
  padding and scrolls inside its own regions; give scroll containers `position: relative` so that visually hidden texts stay inside
  them.

## Responsive tables {#responsive-tables}

A `DataTable` fits the box it is in: its scroll region is a size container (`css/tables.css`), so columns, long values and row
actions adapt to the width of the table's box, not of the window: the same table fits a full-width section at 1200 px, a half-width
card at 1440 px and a phone. `ResponsiveTableTests` (E2E) checks every page with tables at 1200 and 1440 px.

- **Column priority.** Mark less important columns on the header and the row cell with `ci-col-{tier}`: the column is shown only
  while the box is at least that wide: `sm` 480 px, `md` 640 px, `lg` 860 px (a full-width table at 1200 px), `xl` 1060 px (a
  full-width table at 1440 px), `xxl` 1240 px. Unmarked columns always show.
- **Merged values.** `ci-merge-{tier}` shows an element only while the `ci-col-{tier}` columns are hidden, so a hidden column's value
  moves under another one (`<div class="ci-cell-sub ci-merge-lg">…</div>`) instead of disappearing.
- **Long values.** `<Truncated Text="…" />` keeps a value on one line, cuts it off with an ellipsis and shows the full text as
  tooltip; the column narrows before the table grows. Headers wrap between words when the column is squeezed.
- **Row actions.** `<RowActions>` with `<RowAction Icon Label AriaLabel OnClick|Href />`: buttons in the row, only their icons below
  `LabelsFrom` (the label stays the accessible name and becomes the tooltip; `Labels="false"`: always icons), one *Actions* menu
  below `MenuBelow`. Extra attributes (`data-testid`) go to the button in the row only.
- **MinWidth.** `DataTable MinWidth` is the phone fallback (the table scrolls inside its region below it), not the desktop width:
  keep it small (320 px) and let the priorities make the table fit.

## Tests {#tests}

- bUnit (`tests/ContextIndex.Web.Tests`): component behaviour (`UiComponentTests`, `SharedComponentTests`, the motion catalogue in
  `MotionComponentTests`), form validation
  (`FormValidationUiTests`), pages, global search (`GlobalSearchUiTests`), localization.
- Playwright (`tests/ContextIndex.E2ETests`): role and label locators and `data-testid` attributes; `MotionTests` records which
  animation each state shows (the `data-motion` attribute of every component) and checks the reduced versions and the off-screen pause;
  `ResponsiveAndAccessibilityTests`
  checks a 390 px viewport for horizontal overflow and runs structural accessibility checks (names, labels, landmarks, ARIA references,
  duplicate ids) on the main pages; `ContentSecurityPolicyTests` checks the policy in a real browser.

## The sections of the component page {#ui-kit-sections}

The page `/ui-kit` (administrators) is divided into these sections: <span class="ci-ui" data-key="KitButtons">Buttons and identity</span>, <span class="ci-ui" data-key="KitInputs">Inputs</span>, <span class="ci-ui" data-key="KitStatus">Status, certainty and badges</span>, <span class="ci-ui" data-key="KitFeedback">Feedback and overlays</span>, <span class="ci-ui" data-key="KitData">Data table</span>, <span class="ci-ui" data-key="KitStates">Empty, error and denied states</span>, <span class="ci-ui" data-key="KitCharts">Metrics and charts</span>, <span class="ci-ui" data-key="KitEvidence">Code, evidence and graph</span>, <span class="ci-ui" data-key="KitMotion">Animations</span>.

## Related pages {#related-pages}

- [Localization](./localization.md).
- [Documentation and screenshots](./documentation.md): the documentation site uses the same colour tokens and fonts.
- [Architecture](./architecture.md).
- [Tests](./testing.md).
