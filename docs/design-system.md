# Design system

The web UI (`src/ContextIndex.Web`) is a developer console built with plain CSS and Razor components — no UI framework.
This page describes the building blocks; the live reference is the administrator-only page **`/ui-kit`**, which renders
every component in the dark and the light theme side by side.

## Files

| File | Purpose |
|---|---|
| `wwwroot/css/tokens.css` | Design tokens (`--ci-*` custom properties) for the dark default and `[data-theme="light"]`. |
| `wwwroot/css/fonts.css` | `@font-face` rules for the self-hosted fonts in `wwwroot/fonts` (OFL 1.1, see THIRD-PARTY-NOTICES.md). |
| `wwwroot/css/base.css` | Element defaults, focus ring, selection, scrollbars, reduced motion, skip link. |
| `wwwroot/css/layout.css` | Application shell (sidebar, drawer, top bar), page wrapper, page grids, auth card, print rules. |
| `wwwroot/css/forms.css` | Fields, labels, inputs, selects, checkboxes/switches, radios, fieldsets, form grids. |
| `wwwroot/css/utilities.css` | Small layout and text helpers (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted`, …). |
| `wwwroot/css/tables.css` | [Responsive tables](#responsive-tables): column priorities (`ci-col-*`), merged values (`ci-merge-*`), cut-off values (`Truncated`) and row actions (`RowActions`), by the width of the table's box. |
| `wwwroot/css/motion.css` | The [motion catalogue](#motion): the fifteen loading animations, their reduced-motion versions and the off-screen pause. |
| `wwwroot/js/theme-init.js` | Sets `data-theme` on `<html>` before the first paint (stored choice, else `prefers-color-scheme`), and `ci-rm` under `prefers-reduced-motion`. |
| `wwwroot/js/motion.js` | Keeps `ci-rm` current, pauses animations that are off-screen (`data-offscreen`) or in a hidden tab (`ci-tab-hidden`), SMIL included. |
| `wwwroot/js/ci.js` | ES module: theme, clipboard, `<dialog>` helpers, keyboard shortcuts, roving focus, graph panning. |
| `Components/UI/*` | The component library (namespace `ContextIndex.Web.Components.UI`). |
| `*.razor.css` | Component-scoped styles (CSS isolation). Pages wrap their markup in `<div class="ci-page">` so `::deep` works. |

The stylesheets are loaded in `Components/App.razor` in the order above, followed by the bundled scoped styles. The CSP
allows only `script-src 'self' 'unsafe-inline'`; all scripts are files under `wwwroot/js`.

## Themes

Dark is the default. The theme toggle in the top bar (and on the sign-in pages) stores the choice in `localStorage`
(`ci-theme`); without a stored choice the operating system preference applies. Any element can set `data-theme` to render
a subtree in the other theme (used by `/ui-kit`).

## Tokens

- **Surfaces:** `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected`, borders
  (`border`, `border-subtle`, `border-strong`, `border-focus`) and `control-border` for form controls.
- **Text:** `text`, `text-strong`, `text-2`, `text-muted`, `text-dim`.
- **Accent:** `accent` (teal), `accent-2` (violet, used sparingly), `on-accent`, soft/border variants, `inverse-*`.
- **Brand:** `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` (themed: the dark or light variant of the mark
  and wordmark) and the fixed brand palette `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`
  ([docs/brand](brand/README.md)). Only the brand components use them.
- **Status:** `success`, `info`, `warning`, `error`, each with `-text`, `-soft` and `-border`.
- **Code and evidence:** `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*`.
- **Charts:** `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis`.
- **Type:** `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk); sizes `text-xs` … `text-xl`.
- **Spacing, radius, motion:** `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease`; `motion-shine` (the
  skeleton sheen) and `motion-glow` (the strength of the long-task aura's glow), themed.
- **Layout:** `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h(-sm|-lg)`.

Use tokens, never literal colors, in component styles.

## Contrast (WCAG 2.2 AA)

Every text token is checked on every surface token (4.5:1), and non-text elements — control borders, focus ring, status
and chart marks — against the surfaces they sit on (3:1): 122 pairs per theme, no failures. Lowest values:

| Theme | Text (≥ 4.5) | Non-text (≥ 3) |
|---|---|---|
| Dark | `text-dim` / `line-number` on `surface-3`: 4.85 | `control-border` on `surface-2`: 3.21 |
| Light | `text-dim` / `line-number` on `surface-3`: 4.77 | `chart-1` on `surface`: 3.30 |

Body text (`text` on `bg`) is 16:1 in dark mode. When a token changes, re-check the pairs.

## Components

| Group | Components |
|---|---|
| Shell | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (with `GlobalSearch`, see below), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews`: a dot on the avatar and *New* at *Release notes* after an upgrade), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`; `WhatsNewNotice` (`Components/Shared`, the one-time "ContextIndex was updated" notice in the `ToastHost` slot above the toasts) |
| Brand | `BrandMark` (the mark, variants `Auto`/`Dark`/`Light`/`Mono` via `BrandTheme`), `BrandWordmark`, `BrandLogo` (horizontal lockup), `AssistantMark` (the AI assistant's mark: the brand mark with a sparkle instead of the dot; `Simplified` for 20 px and below, `Active` pulses the sparkle, not with reduced motion; the line icon `Icons.Assistant` for navigation) — see [docs/brand](brand/README.md) |
| Primitives | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (meters: usage, quality, memory), `Tooltip`, `Highlight` |
| Motion | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` - see [Motion](#motion) |
| Inputs | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (also as switch), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Data | `DataTable` with `SortHeader` and `Pagination` (10/25/50), `RowActions`/`RowAction` and `Truncated` ([responsive tables](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Code and evidence | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Graph | `DependencyGraph` — node buttons over SVG edges, certainty styles (verified, documented, inferred, unknown), zoom/fit/pan, a list fallback below 720 px |
| Overlays and feedback | `Dialog` (native `<dialog>`; sizes `Small`, `Medium`, `Large` and `Wide` - a nearly full-viewport master-detail work dialog whose panes scroll on their own, full screen below 900 px; never open a dialog on top of another: show the next step inside it), `ConfirmService` + `ConfirmHost`, `ToastService` + `ToastHost`, `Drawer`, `Menu`/`MenuItem` |
| Validation | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, field `Error` + `Id` |
| AI chat (`Components/Shared/Chat`) | `ChatAnswer` (message row with avatar, model and time, project data lookups as quiet buttons, a collapsible reasoning panel, summary line, paragraph origin labels when origins are mixed, compact source cards behind "Sources (n)", copy/regenerate/feedback actions), `ChatSources` (sources grouped by project data/project/web/memory for the side sheet), `ChatOptionRow` (an option with its effective value, Default/Custom badge, default, limit and reset), `ChatUsageView` (chat usage figures, charts and tables), `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges` (what a model can do: *Can think (switchable)*, *Thinks*, *No reasoning*, *Uses project tools*; badges with tooltip and screen-reader text), `ChatThinkToggle` (the composer's *Think* toggle, `aria-pressed`; disabled with `aria-disabled` but focusable for models that cannot think), `ChatThinkHint` (why and how to get a thinking model), `ChatModelChip` (the current model and its capability icons under the input), `ChatModelPicker` (the composer's model picker: a button and an ARIA listbox - arrows, Home/End, type-ahead, `aria-activedescendant` - with one row per model: state dot, *Default* badge, capability icons, live chat slots as pips with free/total and the queue, device and memory; tooltips plus an accessible description per row; a bottom sheet below 720 px; `ModelPickerInfo` builds the texts; `js/ci.js` `ci.listbox` closes it on a click or focus outside), `ModelCapabilityIcons` (the lightbulb - filled while the model thinks, outline while Think is off, none when it cannot think - and the wrench for project tools, each with a tooltip and `aria-label`; the admin lists keep `ModelCapabilityBadges`), `HfHitCard` (a Hugging Face result: selection button as roving item, one-click *Download <quantization> · <size>*, no-GGUF state, download progress) and `HfDetailsPane` (the selected repository, loading/error/license states) |
| States | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Live data | `PageVisibility` (Page Visibility API through `ci.visibility`) and `Poller` (interval refresh that pauses while the tab is hidden and refreshes once when it becomes visible again) |

`LineChart` draws up to four time series in plain SVG: chart colors 1–4 plus distinct dash patterns (never color alone), an
optional threshold line, a legend with the latest values, `role="img"` with a summary (minimum, average, maximum and latest
value per series) and a visually hidden data table (at most 48 evenly spaced rows, always including the latest sample).
Samples further apart than `MaxGap` are not connected, so missing data shows as a gap. Hidden chart tables sit inside a
`visually-hidden` wrapper: tables ignore width and overflow and would otherwise widen the page on phones. `Fill` shades the
area below each line, `Stacked` draws each series on top of the previous ones (parts of a whole, e.g. memory in use + cache)
and `ShowTable` shows the data as a visible, scrollable table instead of the plot (the table alternative of the System
monitor). `Resolution` names what one point is ("Hourly averages") below the plot and in the summary; hover columns (60 per
chart, a native `<title>` each) show the values of their time slice with a point's minimum, maximum and 95th percentile when
`ChartPoint` carries them; series above 1,200 points are thinned per pixel column (first, lowest, highest and last point kept).
`StackedBar` shows parts of a whole on one bar with a legend that repeats every part as text (tones 2 and 4 are
hatched, so colors are never the only cue).

`TimeRangePicker` (Shared) is the time filter of every monitoring page: a `SegmentedControl` of presets (1 h … 1 year; presets
longer than `MaxDays`, the retention of the page's data, are disabled with the reason as title; optionally *Live*) plus *Custom*,
which opens two `datetime-local` fields (display time zone, limited to the retention) with *Apply*; an applied custom range is shown
as a summary button that reopens the fields. Pages keep the `TimeRangeSelection` in the URL query (`QueryParameters`, read back with
`FromQuery`) and navigate with `replace: true`. The picker wraps on phones and uses logical properties only (RTL).

The monitoring UI's application components live in `Components/Shared`: `SystemIndicator` and `NotificationBell` (top bar),
`RequestAnalyticsView` (totals, trends, status codes, slowest and top groups of request analytics), the System monitor panels
in `Components/Shared/SystemMonitor` (`CpuPanel`, `MemoryPanel`, `DisksPanel`, `NetworkPanel`, `GpuPanel`, `SensorsPanel`,
`ContainerPanel`, `ProcessPanel`, the per-core `CoreGrid` and `MeterRow`) and the `MonitoringUi`
formatting helpers (see [OBSERVABILITY.md](OBSERVABILITY.md#user-interface)).

## Global search

The field in the top bar (`Components/Shared/GlobalSearch`, placed through `TopBar Search`) searches everything the signed-in user
may see. Ctrl/⌘+K (or `/` on pages without their own search field) focuses it; focusing or clicking it opens the results.

- **Pattern.** An ARIA combobox (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`) with a listbox of `role="group"` sections labelled by their headings and `role="option"` rows. The focus stays
  in the field; ↑/↓ move the active option (wrapping), Enter opens it, Tab/Shift+Tab move to the first option of the next/previous group,
  Escape closes (or returns from a single group to all results). Enter without an active option, and the last option *See all results
  for "…"*, open the search page with the query. A polite live region announces the number of results once all groups have answered.
  `wwwroot/js/ci.js` (`ci.palette`) only suppresses the browser's default actions of these keys, closes on a click or focus outside,
  scrolls the active option into view and stores recent searches and opened items per user in `localStorage` (`ci-gs-recent:<user>`,
  six each, shown while the field is empty).
- **Groups** (`ContextIndex.Web.QuickSearch`), each authorized like the page it opens: *Pages and settings* (`NavCatalog` and the
  `QuickSearchCatalog.Settings` fields, labels matched in the UI language and in English, administrator entries for administrators only;
  a setting opens its page and focuses its field through `ci.palette.focusWhenReady`), *Actions* (*New project*, *New chat*, *Open
  settings*, *Create an API key*, *Index project X* for projects the user manages when the query names the action), *Projects* (readable
  projects), *Code and docs* (keyword search over the readable projects — the hybrid search stays on the search page), *Entities and
  symbols*, *Chat conversations* (the user's own, by title and by their questions, never answers), *Logs* (indexing log entries of the
  readable projects: diagnostics of the most recent 5,000 entries and the errors of the most recent 500 runs, by message, file, stage or
  component; server paths redacted and not searchable for projects the user cannot manage; an entry opens its run's log filtered to its
  file), *API keys* (names; administrators see all keys), *Models* (administrators: every installed chat and embedding model; other
  signed-in users: only the chat models they may choose in the chat, by display name, while the chat is enabled), and for administrators
  *Plugins* (only plugins in effect from an approved, unchanged package: not unapproved, changed, failed or revoked ones), *Users*,
  *OAuth clients* and *Audit log* (the most recent 5,000 entries). All rules are checked by `QuickSearchService` on the server, not by
  the component. At most five items per group; *Show all in …* lists one group with up to 25.
- **Performance.** Pages, settings and actions are matched on the circuit at once (in memory). After a 150 ms pause the management
  database groups run in one DI scope and code and symbols each in their own (per-user operation limit), all off the circuit
  (`CircuitWork`); groups appear as they answer. Every keystroke cancels the previous query, which interrupts its SQLite reads.
  Measured on three synthetic projects with 28,800 chunks (`QuickSearchPerformanceTests`, median): pages/settings, projects, users,
  API keys, audit and models 0–4 ms; symbols 1 ms (SQLite) / 7 ms (PostgreSQL); code 8 ms / 26 ms (hybrid search for comparison:
  22 ms / 90 ms with test embeddings, plus the model's query embedding); a cancelled query ends within 0–5 ms.
- **Layout.** The results open below the field, at least 600 px wide, above the sidebar; on phones (below 720 px) the field and the
  results become a full-screen sheet with a close button. Titles and subtitles take the direction of their text (`dir="auto"`); paths
  (`ci-mono`) and code lines stay left-to-right in Arabic. Matches are marked with `Highlight` (`<mark>`, case- and accent-insensitive).

## Motion

Fifteen animations, each with **one fixed meaning**: the same thing always moves the same way, and nothing else moves. They are built from
the real mark geometry ([docs/brand](brand/README.md): the 64-unit grid, the simplified favicon geometry at 32 px and below) and the tokens,
in plain CSS and SVG (SMIL only for `Orbit` and `SparkMorph`), in `wwwroot/css/motion.css`, used only through their components
(`Components/UI`). The administrator page `/ui-kit` shows every one, live and reduced, in both themes.

| # | Component | Meaning | Where |
|---|---|---|---|
| A1 | `IndexScan` | Generic loading: the index lines draw in | Page and section loading (`Block`), the first load after sign-in (`Routes` *Authorizing*), more lines of a document, a download being verified |
| A2 | `FrameSweep` | Busy button / short inline wait | `Button Loading` (mono, in the button's colour; also the log e-mail, exports and sign-in methods), the submit button of the static account pages after a post (sign-in, two-factor, sign-in link, recovery, setup: `js/motion.js` copies the layout's `#ci-busy-mark`), path checks, the global search's *Searching*, the chat's queue, model load and tool lookups |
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
  the media query.
- **Performance.** Transform and opacity where the effect allows (the sheen, the cards, the dot); the stroke animations repaint a few SVG
  paths; B9 repaints a ring and a blurred glow every frame and is limited to one long task. No animation changes layout (the aura is drawn
  outside the content box, the model card's row keeps its height). `js/motion.js` marks off-screen `.ci-motion` roots (IntersectionObserver)
  and the hidden tab: their CSS animations pause and SMIL timelines are paused. Looping parts of one animation share one period (staggered
  delays inside the same period), so they never drift apart; progress follows real values, never a demo loop.
- **Right to left.** The marks are never mirrored; the shimmer and the skeleton sheen run in the reading direction, the constellation is
  mirrored, source line ranges stay left to right.
- **Brand.** Moving parts of the mark is an accepted exception for loading states only ([docs/brand](brand/README.md#loading-animations));
  the static logo never animates.

## Actions and labels

Actions and information must never look alike:

- **Actions are buttons.** Anything that does something - saves, sets a default, activates, opens a panel or a side sheet, navigates as a
  call to action - is a `Button` (a link styled as a button when it navigates: `Button Href=…`). Use `Variant` for the weight (primary for
  the main action, secondary for normal actions, ghost for low-emphasis actions, danger for destructive ones). Toggle buttons set `Pressed`
  (rendered as `aria-pressed`, with a check mark or a changed icon in the on state - never color alone).
- **Information is a badge.** `Badge` and `StatusChip` are never interactive: no click handler, no link, no tab stop. They label state
  ("Default", "In chat", "Installed", "Redacted") next to the actions that change it (for example the default model shows a "Default" badge,
  every other installed model a "Set as default" button). Next to buttons, badges use the soft or outline variants so that they never look
  like a filled (primary) button.
- **Filter chips are filters only.** `FilterChip` is either a filter toggle (`Pressed`, check mark when on) or an applied filter with a
  remove button (`OnRemove`). A chip without either throws - use a `Button` for actions. Do not style links or buttons as pills or tags.
- The AI chat's paragraph origin labels (`.ci-origin`) are information: small, square-cornered labels with an icon, never focusable; the
  citation markers in the text (`P1`, `W1`) are the links that open the sources.

## Validation

Every validation problem is shown where it is, and nothing relies on color alone:

- **Field:** `TextField`, `NumberField`, `Select` and `PathInput` take `Error` (or an error `State`): error border, the message under
  the field with an icon, `aria-invalid="true"` and `aria-describedby` pointing at the message. Give validated fields a stable `Id`.
- **Section:** `Section ErrorCount="n"` draws the error border and a marker on the start edge (right in Arabic) and adds an "n problems"
  label to the heading. Folder rows (`SourceFolderRow`, `FolderEditor`) are marked the same way.
- **Wizard:** `Stepper Invalid` marks steps with problems (error marker, "!" and "Needs attention" instead of the check mark).
- **Summary:** `ErrorSummary Issues=… Attempt=…` is an alert callout listing each problem as a button "Label: message" that scrolls to
  the field and focuses it (`ci.form.focusField`, a container focuses its first invalid control). When `Attempt` changes (a submit
  failed) the first problem's field receives the focus once; problems without a field are listed without a link.
- **Pages** derived from `AppComponentBase` get `ValidationAttempt` (incremented by `TryAsync` on validation errors, or by
  `ValidationFailed()` after client-side checks) and `IssuesFor(new ValidationField(key, label, id), …)`, which turns the service's
  validation keys into summary entries in form order (`IssuesOnlyFor` ignores keys of other forms on the page); `ErrorCountFor(keys)`
  gives a section's count.
- **Submit buttons stay enabled.** Instead of a disabled button with a reason somewhere else, the submit lists what is missing, marks
  it and moves the focus there. Required values are flagged after the first attempt; invalid values while typing.
- Error colors: `error` for borders and markers (non-text 3:1: 8.3 dark, 4.7 light on `surface`), `error-text` for messages (9.4 dark,
  5.9 light on `error-soft`).

## Rules

- **Real data only.** Components never show sample values; features the backend does not have are hidden or disabled with
  an explanation.
- **Never color alone.** Status, certainty and validation use an icon and text besides the color.
- **Keyboard.** Every action is reachable by keyboard; composite widgets (segmented controls, tabs, menus) use roving
  focus with arrow keys; Ctrl/⌘+K opens the global search, `/` focuses the page's own search field (else the global search);
  dialogs trap focus and return it on close.
- **Names.** Icon-only buttons require `AriaLabel` (the component throws otherwise); copy buttons name what they copy.
- **Live regions.** Toasts use a polite status region (errors: an assertive alert region, kept until dismissed);
  long-running work shows determinate progress when measurable (`LogoProgress`), loading states their animation with words
  ([Motion](#motion)).
- **Secrets and paths.** Secrets are shown once (API key creation) and never again; server paths are shown only to
  administrators.
- **Localization.** All text comes from `Resources/SharedResource(.<code>).resx` (nine UI languages, docs/LOCALIZATION.md);
  the completeness test fails on hard-coded English in markup.
- **Right-to-left.** Arabic renders with `dir="rtl"`: use logical properties (`margin-inline-start`, `inset-inline-end`,
  `text-align: start`), never `left`/`right`; directional icons mirror automatically (`Icons.IsDirectional`); code,
  paths and identifiers (`ci-mono`) and table numbers (`ci-num`) stay left-to-right (`css/rtl.css`).
- **Responsive.** The sidebar becomes a drawer below 1024 px; pages must not scroll horizontally at 390 px. Tables fit the
  box they are in from 1200 px on ([responsive tables](#responsive-tables)); scrolling inside a table's own region is the
  last resort on phones.
- **Full-bleed pages.** A page whose root has `ci-page-fullbleed` (the AI chat) fills the content area below the top bar without padding
  and scrolls inside its own regions; give scroll containers `position: relative` so visually hidden texts stay inside them.

## Responsive tables

A `DataTable` fits the box it is in: its scroll region is a size container (`css/tables.css`), so columns, long values and
row actions adapt to the width of the table's box, not of the window - the same table fits a full-width section at 1200 px,
a half-width card at 1440 px and a phone. `ResponsiveTableTests` (E2E) checks every page with tables at 1200 and 1440 px.

- **Column priority.** Mark less important columns on the header and the row cell with `ci-col-{tier}`: the column is shown
  only while the box is at least that wide - `sm` 480 px, `md` 640 px, `lg` 860 px (a full-width table at 1200 px),
  `xl` 1060 px (a full-width table at 1440 px), `xxl` 1240 px. Unmarked columns always show.
- **Merged values.** `ci-merge-{tier}` shows an element only while the `ci-col-{tier}` columns are hidden, so a hidden
  column's value moves under another one (`<div class="ci-cell-sub ci-merge-lg">…</div>`) instead of disappearing.
- **Long values.** `<Truncated Text="…" />` keeps a value on one line, cuts it off with an ellipsis and shows the full
  text as tooltip; the column narrows before the table grows. Headers wrap between words when the column is squeezed.
- **Row actions.** `<RowActions>` with `<RowAction Icon Label AriaLabel OnClick|Href />`: buttons in the row, only their
  icons below `LabelsFrom` (the label stays the accessible name and becomes the tooltip; `Labels="false"`: always icons),
  one *Actions* menu below `MenuBelow`. Extra attributes (`data-testid`) go to the button in the row only.
- **MinWidth.** `DataTable MinWidth` is the phone fallback (the table scrolls inside its region below it), not the desktop
  width: keep it small (320 px) and let the priorities make the table fit.

## Tests

- bUnit (`tests/ContextIndex.Web.Tests`): component behavior (`UiComponentTests`, the motion catalogue in `MotionComponentTests`), shared
  components, pages, localization.
- Playwright (`tests/ContextIndex.E2ETests`): role/label locators and `data-testid` attributes; `MotionTests` records which animation each
  state shows (the `data-motion` attribute of every component) and checks the reduced versions and the off-screen pause; `ResponsiveAndAccessibilityTests`
  checks a 390 px viewport for horizontal overflow and runs structural accessibility checks (names, labels, landmarks,
  ARIA references, duplicate ids) on the main pages.
