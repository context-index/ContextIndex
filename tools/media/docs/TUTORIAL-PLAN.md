# ContextIndex video tutorials: production plan

This plan covers how the tutorials are made and which tutorials to make, and it records the method so that anyone (a person
or an AI agent) can make the next one the same way. It goes with the feature catalog in `tools/media/catalog`:

| File | What it is |
|---|---|
| `features.jsonl` | 2,717 catalog entries, one per page, section, element, action, setting, dialog and behaviour of the dashboard, each grounded in the code (sources, resource keys, settings, API, CLI, audit events) |
| `tutorials.jsonl` | the 73 planned tutorials, each with the catalog ids it covers (`media catalog import-tutorials`) |
| `CATALOG.md` | the catalog as a readable tree with what covers every feature (`media catalog coverage` for the counts) |

**In numbers:** 73 tutorials in 11 groups, about 241 minutes of video in total (most between 2 and 4 minutes),
about 137,485 narration characters. All 2,242 leaf entries of the catalog are covered by at least one tutorial; only the
internal UI kit (and a few never-shown pieces) are skipped on purpose. On the ElevenLabs Starter plan (36,824 characters a
month, about 3,200 already used this month) the voice-overs need **5 billing cycles**, keeping 10 % of every cycle back
for retakes (4 cycles without that reserve).

---

## 1. How a tutorial is made (repeat exactly)

The sample `tutorial-load-chat-model.mp4` (74.6 s) is the reference. Its project (scripts, recorder, composition) is in
`tools/media/remotion/src/compositions/tutorial-load-chat-model`, with its scripts and recorder in `tools/media/remotion/scripts/tutorial-load-chat-model` and `tools/media/remotion/recorder/tutorial-load-chat-model`.

### 1.1 Principles
- **The real app, really clicked.** Every tutorial records the running ContextIndex web app. Nothing is mocked or redrawn:
  clicks, saves and audit events happen for real. The only drawn layer is the pointer, ripple, highlight, camera and step label.
- **One goal per tutorial.** The title states the outcome ("Load a chat model on the hardware you choose"). Everything shown
  serves that goal; neighbouring features get their own tutorial.
- **Explain every field you show.** The owner's rule after the sample: if a card or form is on screen, each of its fields is
  explained in that tutorial or in one it links to. The catalog (`covers`) is the checklist.
- **No subtitles and no narration text on the picture.** Subtitles are separate files (`.vtt`) if ever needed, never burned in.
- **Never call ContextIndex "open source".** It is source-available (CISAL 1.0).

### 1.2 Deterministic setup
1. **Build:** publish ContextIndex.Web (Release) from `git archive` of a named `main` commit into a scratch folder. Never run the
   owner's instance and never build in the main working copy. Write the commit into the tutorial's README.
2. **Data:** start from a copy of a demo-data profile (section 4), never from live data:
   `ContextIndex__DataDirectory=<scratch>/tut-run/data`, models from the shared caches
   (`ContextIndex__Chat__ModelsDirectory=…/cache/chat-models`), no downloads unless the tutorial is about downloading.
3. **Run** on a free local port (the sample used `http://127.0.0.1:5391`), English UI, dark theme, admin `admin` with the
   showcase password (from the private ops handbook; never written into the repo or the video).
4. **Reset before every take** with a helper tab or the API: unload all models, put settings the tutorial changes back to
   their defaults, clear toasts and notifications that would appear in the shot, and (for first-load behaviour such as the GPU
   self-test) remove the cached result (`recorder/reset-selftest.py`) and restart.
5. **Neutral screen:** local paths shown neutrally (`lib.mjs`), the live resource indicator hidden unless it is the subject,
   no personal names, e-mail addresses, tokens or machine-specific secrets in the picture.
6. **Quiet machine:** close heavy programs; warm-ups and GPU self-tests run in real time and get slow on a busy machine.

### 1.3 Recording (Playwright + Chrome DevTools screencast)
- Headless Chrome driven by Playwright (`playwright-core`), viewport **1440 × 810 CSS px at device scale 1.5** → frames of
  **2160 × 1215**. Capture with the CDP screencast (`Page.startScreencast`, lossless PNG frames with timestamps) and turn them into a
  constant **30 fps** clip.
- The recorder logs everything the composition draws into `src/events.json`: pointer path, clicks, highlight boxes, zoom
  targets, step labels, where each narration line starts, and load phases.
- **Pacing:** each step lasts as long as its narration line (lengths from `src/voice.json`) **plus 0.9 s**. Real waits (a model
  load, an indexing run) take their real time; only an unusually long wait may be played faster, and then the composition shows a
  small "N× speed" badge for exactly that span (`retime.py`).
- **Selectors:** use stable selectors. Today these are `data-testid`; from now on use the catalog ids, which a later change puts
  into the markup as `data-ui-id` (section 3). Never select by position or by visible text that changes with live values.
- **Native `<select>` popups:** headless Chrome draws no popup for a native select. While the pointer "chooses", the recorder
  draws the select's own options (texts and disabled states read from the element) in a list under it, then sets the value
  with `selectOption`, which is the real change. Match options by `value`, never by label text: labels contain live values
  (the sample's "Automatic (… RTX 5080)" broke label matching).

### 1.4 The drawn layer (Remotion composition)
- **Window:** the 2160 px recording shown at **1600 × 900** inside a window frame (36 px title bar), **centred** on a
  1920 × 1080 canvas with the brand backdrop; an opening lockup before and a closing lockup after the clip.
- **Pointer:** a classic white arrow with a dark edge and a soft shadow. Moves are eased (cubic in-out, about 0.9 s per move;
  shorter for small hops); the pointer presses slightly (−12 %) on a click and fades in at the start and out at the end.
- **Click ripple:** a short mint ripple at the click point (about 0.7 s).
- **Highlight:** a mint ring (2.5 px) with a soft glow around the element being explained, plus a light dim (22 %) of the rest;
  fade in about 0.35 s, out about 0.3 s. One highlight at a time. Pad the box by about 8 px so the ring does not cover the
  element's own border or a neighbour (pitfall in the sample: rings overlapping adjacent cards).
- **Camera:** gentle zoom on the element being explained, **at most 1.18×** (the 2160 px source stays sharp in the 1600 px
  window), critically damped so zooms and pans glide, clamped so the view never leaves the recorded page. Zoom out before a
  toast or a dialog appears elsewhere (pitfall: zoom cropped toasts in the sample).
- **Step labels:** a small label centred above the window ("1 · Open Local AI models"), one per step, numbered, sentence case,
  at most about 5 words. They say where we are, not what the voice says.

### 1.5 Voice
- **Main voice: Jesse** (ElevenLabs "Jesse – Elearning", voice id and settings in the private media repo
  `context-index/ContextIndex-Media-Production`, `voice-over/README.md`; model `eleven_multilingual_v2`, speed 1.0). Educational,
  calm, American English, no hype. No other voice without the owner's decision.
- One take per narration line, generated with the previous and next line as context (intonation of the flow). Only missing
  takes are generated; a broken take is redone alone (`eleven.py speak --redo <id>`).
- **Writing:** short sentences, second person, present tense; say what the viewer sees and why it matters; use the UI's own
  English labels; numbers as the UI shows them. Never read live values that change between takes (the sample's tokens per
  second showed "now –" when idle): describe the field ("its speed in tokens per second while it answers"), and if a value must
  be quoted, make sure the recording shows exactly that state.
- About **9.5 narration characters per second of video** including pauses for the UI (the sample: 725 characters in 74.6 s).
- **Loudness:** the voice track is normalised to **−16 LUFS integrated, true peak −1.5 dBTP** (two-pass `loudnorm`), AAC 192 kbit/s.

### 1.6 Length and form
- Most tutorials **1–4 minutes**; split anything longer. One page area per tutorial; prerequisites name the tutorials to watch first.
- Output: **1920 × 1080, 30 fps, H.264 (CRF 18) + AAC**, no burned-in subtitles. File name `tutorial-<id>.mp4`.

### 1.7 Checks before delivery
1. Every catalog id in the tutorial's `covers` is shown or said (tick them off against the narration and the events).
2. The narration matches what is on screen at that moment (no "now –" while saying a number; states as named in the UI).
3. Frame size even and exact (1920 × 1080), 30 fps, duration as planned ±10 %; loudness −16 LUFS ±0.5, true peak ≤ −1.5 dBTP.
4. Pointer never jumps; every click lands on the highlighted element; no ring overlaps a neighbour; no toast or dialog is
   cropped by the zoom; the step labels are in order.
5. No personal data, paths, tokens or secrets visible; dark theme and English throughout.
6. Stills of the key frames (`stills.mjs`) and a review copy go to the owner's local review folder before anything is published.

### 1.8 Known pitfalls (from the sample)
- **Odd frame heights:** screencast frames can arrive with an odd height (e.g. 1215 px); H.264 4:2:0 needs even sizes — scale or
  pad to an even size before encoding, and render the final 1920 × 1080 from the composition, not from the raw clip.
- **Option matching:** select options by value; labels such as "Automatic (… RTX 5080)" contain live device names.
- **Busy machine:** the first-load GPU self-test took 15 s instead of about 3 s on a busy machine. Record on a quiet machine;
  only if needed, play that wait faster with the visible "N× speed" badge.
- **Zoom cropping toasts:** toasts appear at the window edge; zoom out (or keep 1.0×) when a toast is expected.
- **Highlight ring overlap:** pad the highlight box and avoid ringing an element that touches another card.
- **Wording vs live values:** narration must not quote values the recording may not show (tokens/s "now –" when idle).
- **Long paths (Windows MAX_PATH):** Remotion's browser through a `node_modules` junction can exceed MAX_PATH; set
  `REMOTION_BROWSER` to the headless shell's path.

### 1.9 Tools per tutorial (as in the sample)
| Step | Command |
|---|---|
| Voice takes (spends characters; only missing takes) | `python scripts/eleven.py speak` |
| Spoken lengths → `src/voice.json` (no API calls) | `python scripts/voice.py` |
| Recording (app running) → `public/clip.mp4`, `src/events.json` | `cd recorder && node rec.mjs` |
| Shorten an over-long real wait (with badge) | `python scripts/retime.py` |
| Voice track at −16 LUFS + timeline | `python scripts/build-audio.py` |
| Preview / render / stills | `npx remotion studio`, `bash scripts/render.sh`, `node scripts/stills.mjs` |

---

## 2. The tutorial series

Groups follow the order a new user meets the product. Each entry lists its id, length, narration estimate, number of catalog
ids it covers, audience, prerequisites, demo data, the catalog prefixes it covers ("…" = with everything below it) and the
outline. The full list of covered ids is in `tutorials.jsonl` (`covers`).

### A. Getting started — 8 tutorials, 22 min, ~12,540 characters

**`first-run-setup` — Set up ContextIndex for the first time** (3:30, ~2,000 chars, 28 catalog ids)  
Goal: Create the first administrator with the setup token, choose the management database, set up e-mail and decide on usage statistics.  
Audience: Administrator. Prerequisites: none. Demo data: D0.  
Covers: `account.setup`…, `config.setup`…  
Steps: Start the app and copy the setup token from the console → Enter the token and create the administrator → Keep SQLite (mention PostgreSQL and the connector checks) → Decide on anonymous usage statistics (show the preview) → E-mail step: configure or skip → Land on the overview

**`dashboard-tour` — A tour of the dashboard** (3:30, ~2,000 chars, 71 catalog ids)  
Goal: Find your way: side navigation and its sections, badges, project switcher, instance card, breadcrumbs, phone drawer, confirmations and messages.  
Audience: Everyone. Prerequisites: `first-run-setup`. Demo data: D1.  
Covers: `layout`…, `admin`; except `layout.top-bar.search`, `layout.top-bar.language`, `layout.top-bar.theme`, `layout.top-bar.help`…  
Steps: Side navigation sections and the badges → Project switcher → Instance card (local/central, MCP, OAuth) → Collapse the navigation, breadcrumbs → Phone width: the drawer → Confirmation dialog and toasts → What's new notice after an upgrade → Error banner and access denied (brief)

**`messages-and-confirmations` — Confirmations, messages and error states** (2:00, ~1,140 chars, 16 catalog ids)  
Goal: Recognise the app's confirmation dialogs, toast messages, the What's new notice and the error and access pages.  
Audience: Everyone. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `layout.confirm-dialog`…, `layout.toasts`…, `layout.whats-new-notice`…, `layout.error-banner`…, `layout.access-denied`…, `layout.not-found`… (+3 more)  
Steps: A risky action asks first (destructive button) → Toasts: success, information, error (errors stay) → What's new after an upgrade → Connection error banner and reload → Access denied and page not found

**`overview-page` — The overview page** (3:00, ~1,710 chars, 45 catalog ids)  
Goal: Read the overview: key figures, indexing throughput, system health, projects, items that need attention and recent activity.  
Audience: Everyone. Prerequisites: `dashboard-tour`. Demo data: D1, D7.  
Covers: `home`…  
Steps: Header actions (reports, operations, add project) → The hero shortcuts → KPI tiles → System health and its links → Projects table → Needs attention (failed run, never indexed, backlog) → Source policy box (administrators) → Live updates

**`global-search` — Find anything with the global search (Ctrl K)** (3:00, ~1,710 chars, 31 catalog ids)  
Goal: Use the command search to jump to pages, settings, projects, code and entities, and run quick actions.  
Audience: Everyone. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `layout.top-bar.search`…  
Steps: Open with Ctrl/Cmd K → Pages and settings appear at once (open a setting: the field flashes) → Projects, documents, entities and conversations stream in → Keyboard navigation → Quick action: index a project → Recent searches → Phone width: full-screen sheet

**`personal-preferences` — Language, theme, help and your user menu** (2:00, ~1,140 chars, 17 catalog ids)  
Goal: Switch the interface language and theme, open the documentation and use the user menu.  
Audience: Everyone. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `layout.top-bar.language`…, `layout.top-bar.theme`…, `layout.top-bar.help`…, `layout.top-bar.user-menu`…, `layout.top-bar.support-heart`…  
Steps: Language switch (nine languages, also the notification language) → Light and dark theme → Help opens the documentation → User menu: profile, API keys, developers, release notes, license, sign out → The support heart

**`sign-in-and-passwords` — Sign in, sign out and reset a forgotten password** (2:30, ~1,420 chars, 41 catalog ids)  
Goal: Sign in with a password, understand lockout, use the reset link and the pages you may meet on the way.  
Audience: Everyone. Prerequisites: none. Demo data: D1, D4.  
Covers: `account.login`…, `account.auth-layout`…, `account.forgot-password`…, `account.reset-password`…, `account.denied`…, `error`…  
Steps: The sign-in page (language and theme on the card) → Wrong password and lockout (5 tries, 15 minutes) → Forgot password: the e-mail link (30 minutes) → Set a new password → Access denied and not-found pages

**`about-support-license` — Release notes, license and support** (2:30, ~1,420 chars, 42 catalog ids)  
Goal: Read what's new, the license (source-available, CISAL 1.0) and the ways to support the project.  
Audience: Everyone. Prerequisites: none. Demo data: D1.  
Covers: `release-notes`…, `license`…, `support`…, `config.support`…, `config.documentation`…  
Steps: Release notes: search, filter, new since your last visit → License page (source-available, CISAL 1.0) → Support page and sponsor links → Where the documentation link comes from


### B. Projects & indexing — 7 tutorials, 25 min, ~14,270 characters

**`add-project` — Add a project** (4:00, ~2,280 chars, 68 catalog ids)  
Goal: Use the wizard to add a project: details, source folders, file types, database, embedding model, indexing schedule and review.  
Audience: Administrator. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `projects`…; except `projects.id`  
Steps: Projects list, filter and sorting → Start the wizard → Details and project id → Code and documentation folders (path check states) → File types → Database choice → Embedding model picker → Indexing schedule → Review and create & index

**`project-page` — The project page and its settings** (3:30, ~2,000 chars, 41 catalog ids)  
Goal: Change a project's general settings, links and schedule, index it now and understand the save bar and danger zone.  
Audience: Administrator / maintainer. Prerequisites: `add-project`. Demo data: D1, D3.  
Covers: `projects.id`…; except `projects.id.folders`, `projects.id.database`, `projects.id.structure`, `projects.id.statistics`  
Steps: Header: index now, full rebuild, search, hierarchy, statistics → General settings and embedding model consequence → Indexing mode and interval → Project links → Save bar and leave guard → Read-only view for readers → Delete (danger zone)

**`source-folders-and-git` — Source folders, Git modes and the source policy** (3:30, ~2,000 chars, 36 catalog ids)  
Goal: Edit a project's folders: file system or Git (working tree, ref, remote), scope and exclusions, and the allowed source roots.  
Audience: Administrator. Prerequisites: `project-page`. Demo data: D1, D7.  
Covers: `projects.id.folders`…, `config.git`…, `config.general.allowed-source-roots`…, `admin.diagnostics.source-policy`…, `home.source-policy`…  
Steps: Folder editor fields → Git modes and refresh → Worktree mixing → Allowed source roots and violations → Fix snippets on Diagnostics

**`project-database` — Where a project's index is stored** (3:30, ~2,000 chars, 35 catalog ids)  
Goal: Understand SQLite vs PostgreSQL project databases, change a project's database safely and handle large SQLite projects.  
Audience: Administrator. Prerequisites: `project-page`. Demo data: D1, D5.  
Covers: `projects.id.database`…, `config.storage`…  
Steps: Database facts → Check connection → Change database (two-step, typed project name) → Migration status, retired databases → Large SQLite hint → Storage options in the configuration

**`project-structure-and-statistics` — Project structure and statistics** (3:30, ~2,000 chars, 46 catalog ids)  
Goal: Read the project's structure (containers, architecture map) and the statistics: indexing, quality and usage.  
Audience: Any signed-in user. Prerequisites: `project-page`. Demo data: D1, D6.  
Covers: `projects.id.structure`…, `projects.id.statistics`…  
Steps: Structure panel and architecture map → Statistics tabs: indexing KPIs → Quality checks and examples → Usage tab → Stale index warning

**`indexing-jobs` — Watch and manage indexing jobs** (4:00, ~2,280 chars, 69 catalog ids)  
Goal: Follow live indexing, filter the run history, open a run, read its log and retry failed files.  
Audience: Any signed-in user. Prerequisites: `add-project`. Demo data: D1, D7.  
Covers: `indexing`…, `indexing.runs.run-id`…; except `indexing.engine`  
Steps: Indexing now (live progress) → Project status → Run history filters → Run statuses → Open a run: metrics, phase timings → Run log, filters and export → Retry failed files → Diagnostics

**`how-indexing-works` — How indexing works: modes, schedule, watcher and CPU budget** (3:00, ~1,710 chars, 29 catalog ids)  
Goal: Understand indexing modes, the queue, retries, the file watcher, index on startup and the CPU limit, and where to change them.  
Audience: Administrator. Prerequisites: `indexing-jobs`. Demo data: D1.  
Covers: `indexing.engine`…, `admin.settings.indexing-defaults`…, `admin.settings.file-types`…  
Steps: Modes: interval, watch, manual → Queue and merged requests → Retries and interrupted runs → CPU budget (default 50 %) → Auto-index after a model download → File types and exclusions in Settings


### C. Search & knowledge — 9 tutorials, 27 min, ~15,390 characters

**`search-basics` — Search your code and documentation** (3:30, ~2,000 chars, 68 catalog ids)  
Goal: Run a search, read the result cards and scores, open a document and use related entities.  
Audience: Any signed-in user. Prerequisites: `add-project`. Demo data: D1.  
Covers: `search`…, `documents`…; except `search.filters`, `search.behavior`, `search.highlight-component`  
Steps: Query and project scope → Result cards (one per document), relative score → Related entities → Open a document: content, outline, details → Share the URL

**`search-modes-and-filters` — Search modes, filters and quality settings** (3:00, ~1,710 chars, 35 catalog ids)  
Goal: Choose hybrid, keyword or semantic search, filter results and understand the fallback and warm-up.  
Audience: Any signed-in user. Prerequisites: `search-basics`. Demo data: D1, D9.  
Covers: `search.filters`…, `search.behavior`…, `config.search`…, `admin.settings.search-defaults`…, `layout.degraded-mode-notice`…  
Steps: Modes and 'mode used' → Filters (kinds, linked projects, certainty) → Fallback to keyword when no embedding model → Warm-up after start → Defaults and test-file penalty in Settings

**`explore-entities` — Explore entities and their relationships** (3:30, ~2,000 chars, 46 catalog ids)  
Goal: Find an entity and read its page: header, certainty and resolution, relationships, notes and evidence.  
Audience: Any signed-in user. Prerequisites: `search-basics`. Demo data: D1.  
Covers: `explore`…, `explore.entity`…; except `explore.hierarchy`, `explore.table`, `explore.entity.trace`, `explore.entity.diagram`…  
Steps: Find entities and filter results → Entity page header → Certainty levels (verified, documented, inferred, unknown) → Relationships tables → Evidence filters

**`trace-dependencies` — Trace dependencies of an entity** (2:30, ~1,420 chars, 23 catalog ids)  
Goal: Trace what an entity depends on and what depends on it, with depth, diagram and evidence.  
Audience: Any signed-in user. Prerequisites: `explore-entities`. Demo data: D1.  
Covers: `explore.entity.trace`…, `explore.entity.diagram`…, `explore.entity.impact`…  
Steps: Trace direction and depth → Diagram view → Jump to impact

**`documentation-hierarchy` — The documentation hierarchy** (2:00, ~1,140 chars, 17 catalog ids)  
Goal: Browse a project's documentation as a hierarchy and spot issues.  
Audience: Any signed-in user. Prerequisites: `search-basics`. Demo data: D1.  
Covers: `explore.hierarchy`…  
Steps: Options → Sections tree → Issues

**`database-table-details` — Database tables: columns, keys and usage** (2:30, ~1,420 chars, 19 catalog ids)  
Goal: Open a table's details: columns, keys, indexes, triggers, definitions and where it is used.  
Audience: Any signed-in user. Prerequisites: `explore-entities`. Demo data: D1.  
Covers: `explore.table`…  
Steps: Open a table → Columns, keys, indexes → Referenced by / used by → Documentation and definitions

**`impact-analysis` — Impact analysis before a change** (3:00, ~1,710 chars, 29 catalog ids)  
Goal: See what a change to an entity may affect: confirmed vs possible impact, depth, diagram and export.  
Audience: Any signed-in user. Prerequisites: `explore-entities`. Demo data: D1.  
Covers: `impact`…  
Steps: Choose the entity and depth → Confirmed and possible impact → Graph and Mermaid export → The disclaimer and incomplete projects

**`graph-explorer` — The graph explorer: architecture, files, knowledge, cross-project** (4:00, ~2,280 chars, 47 catalog ids)  
Goal: Explore the four graph views, their parameters, the canvas and the table alternative.  
Audience: Any signed-in user. Prerequisites: `explore-entities`. Demo data: D1.  
Covers: `graph`…; except `graph.evidence`, `graph.workbench`  
Steps: Landing and the four views → Parameters (project, depth, max nodes) → Canvas: zoom, pan, expand → Completeness and partial results → Table on narrow screens

**`graph-evidence-and-workbench` — Graph evidence and the workbench** (3:00, ~1,710 chars, 30 catalog ids)  
Goal: Inspect the evidence behind edges, use the workbench and know the graph limits.  
Audience: Any signed-in user. Prerequisites: `graph-explorer`. Demo data: D1.  
Covers: `graph.evidence`…, `graph.workbench`…, `admin.settings.graph-limits`…  
Steps: Select an edge: evidence panel → Expand evidence → Workbench → Limits in Settings


### D. AI chat — 6 tutorials, 20 min, ~11,410 characters

**`chat-first-question` — Ask your first question in the AI chat** (3:00, ~1,710 chars, 39 catalog ids)  
Goal: Ask a general question, watch the answer stream, stop it, and read the answer's metrics.  
Audience: Any signed-in user. Prerequisites: `dashboard-tour`. Demo data: D2.  
Covers: `chat.welcome`…, `chat.composer`, `chat.composer.input`…, `chat.composer.send`…, `chat.composer.stop`…, `chat.composer.mode-general`… (+16 more)  
Steps: Welcome screen → Type and send (keyboard) → Streaming phases and queue → Stop → Copy, regenerate, feedback → Metrics

**`chat-with-your-projects` — Ask about your projects with cited sources** (4:00, ~2,280 chars, 45 catalog ids)  
Goal: Let the chat use your projects: scope, the access request, citations and the sources panel.  
Audience: Any signed-in user. Prerequisites: `chat-first-question`. Demo data: D2.  
Covers: `chat.composer.mode-projects`…, `chat.composer.scope`…, `chat.composer.scope-toggle`…, `chat.log.consent`…, `chat.sources-drawer`…, `chat.log.answer`…; except `chat.log.answer.body`, `chat.log.answer.copy`, `chat.log.answer.regenerate`, `chat.log.answer.feedback`…  
Steps: My projects mode and scope → The access request (allow once / always) → Tool calls → Citations and source cards → Sources panel → Hidden answers when access is lost

**`chat-models-and-thinking` — Choose a model and let it think** (3:00, ~1,710 chars, 22 catalog ids)  
Goal: Pick a model in the chat, read its state and capabilities, use Think, and handle a model problem.  
Audience: Any signed-in user. Prerequisites: `chat-first-question`. Demo data: D2.  
Covers: `chat.composer.model-picker`…, `chat.composer.think`…, `chat.log.model-issue`…, `chat.notices`…  
Steps: Model picker: state dots, slots, capabilities → Free now / default → Think and its hint → Model issue with alternatives → Notices (model gone, resources)

**`chat-conversations` — Manage conversations** (3:30, ~2,000 chars, 37 catalog ids)  
Goal: Rename, filter and delete conversations, understand background answers, the unseen badge, retention and restarts.  
Audience: Any signed-in user. Prerequisites: `chat-first-question`. Demo data: D2.  
Covers: `chat.sidebar`…, `chat.header`…, `chat.retention`…, `chat.title-auto`…, `chat.background-answers`…, `chat.unseen-badge`… (+4 more); except `chat.header.memory`, `chat.header.export`, `chat.header.options`  
Steps: Conversation list and filter → Rename and delete (all) → Background answers and the '{n} new' badge → Retention → Interrupted after a restart → Phone layout

**`chat-memory-options-export` — Chat memory, options and export** (3:00, ~1,710 chars, 28 catalog ids)  
Goal: Teach the chat facts with memory, adjust a conversation's options and export it.  
Audience: Any signed-in user. Prerequisites: `chat-conversations`. Demo data: D2.  
Covers: `chat.memory-drawer`…, `chat.options-drawer`…, `chat.header.memory`…, `chat.header.export`…, `chat.header.options`…  
Steps: Memory proposals and the memory drawer (conversation / user) → Secret values are replaced → Options drawer → Export

**`chat-web-search-and-privacy` — Web search in the chat and what stays private** (3:30, ~2,000 chars, 33 catalog ids)  
Goal: Turn on web search, understand what is sent, and how answers are built and audited.  
Audience: Any signed-in user. Prerequisites: `chat-first-question`. Demo data: D2.  
Covers: `chat.composer.mode-web`…, `chat.privacy`…, `chat.answer-pipeline`…, `chat.audit`…, `chat.usage-records`…, `admin.ai-models.web-consent`… (+2 more)  
Steps: Web mode and its notice (only the question is sent) → Administrator setup of web search → Answer pipeline (context fit, citations, redaction) → Audit and usage records


### E. Local AI models — 9 tutorials, 31 min, ~17,555 characters

**`load-chat-model` — Load a chat model on the hardware you choose** (1:15, ~725 chars, 22 catalog ids, recorded)  
Goal: Pick an installed model, choose its device, load it, check it runs and eject it.  
Audience: Administrator. Prerequisites: `first-run-setup`. Demo data: D2.  
Covers: `admin.ai-models`, `admin.ai-models.catalog`, `admin.ai-models.catalog.entry`, `admin.ai-models.catalog.installed`, `admin.ai-models.catalog.device`, `admin.ai-models.device-select` (+16 more)  
Steps: Open Local AI models → Pick IBM Granite 3.3 2B in the curated models → Choose the device (RTX 5080) → Load: warm-up phases incl. the first-load GPU self-test → Running: device and layers, memory, tokens/s → Eject

**`loaded-model-card` — Every field of the loaded-model card** (4:00, ~2,280 chars, 57 catalog ids)  
Goal: Read a loaded model's card completely: state, badges, live usage, chats, speed, uptime, memory, device, idle unload, instances, events and all actions.  
Audience: Administrator. Prerequisites: `load-chat-model`. Demo data: D2.  
Covers: `admin.ai-models.loaded-card`…, `admin.ai-models.loaded-models`…, `admin.ai-models.model-state`…  
Steps: State chip and its seven states → Badges (default, pinned, placement, reload pending, unloads after n answers) → Live usage (answering, GPU load, process CPU, memory) → Metrics: chats, tokens/s ('now – · last –' when idle), loaded for · idle, per chat, device, memory → Unloads in X if idle → Instances and recent events → Eject, eject when done, stop and eject, reload, set as default → Runtime totals above the cards

**`automatic-idle-unload` — Automatic idle unload and energy saving** (3:00, ~1,710 chars, 16 catalog ids)  
Goal: Understand when a model is ejected automatically, change the idle time globally or per model, and use schedules.  
Audience: Administrator. Prerequisites: `loaded-model-card`. Demo data: D2.  
Covers: `admin.ai-models.energy-saving`…, `admin.ai-models.settings.energy`…, `admin.ai-models.loaded-card.metrics.unload`…, `admin.ai-models.loaded-card.metrics.energy-rule`…, `admin.ai-models.loaded-models.totals.energy`…  
Steps: The 'Unloads in X if idle' line → Energy saving settings (default idle 30 min, checked every 30 s) → Schedules → Per-model rule: change for this model / never unload → What gets audited

**`gpu-acceleration` — GPU acceleration, devices and CPU fallback** (4:00, ~2,280 chars, 33 catalog ids)  
Goal: Read the GPU status, pick devices per model, understand the self-test, fallback to CPU, sharing the GPU and making room.  
Audience: Administrator. Prerequisites: `load-chat-model`. Demo data: D2.  
Covers: `admin.ai-models.status.gpu`…, `admin.ai-models.device-select`…, `admin.ai-models.gpu-sharing`…, `admin.ai-models.make-room`…, `admin.ai-models.auto-load`…, `admin.ai-models.settings.gpu`…  
Steps: GPU status: backend, device, layers, VRAM → Why the GPU is not used (reasons) → Self-test rules and Retry GPU → Device select: automatic, CPU only, a GPU, unusable/missing GPUs, reload prompt → Sharing with embedding models → Making room and auto-load

**`download-chat-models` — Download, verify and delete chat models** (4:00, ~2,280 chars, 49 catalog ids)  
Goal: Add models from the curated catalogue: fit for this machine, licence, download progress, verify, activate, delete.  
Audience: Administrator. Prerequisites: `load-chat-model`. Demo data: D2.  
Covers: `admin.ai-models.catalog`…, `admin.ai-models.download-row`…, `admin.ai-models.license-dialog`…, `admin.ai-models.other-models`…, `admin.ai-models.offline`…, `admin.ai-models.capabilities`… (+1 more); except `admin.ai-models.catalog.device`, `admin.ai-models.catalog.load`  
Steps: Curated models: recommended, fits this machine, GPU fit → Capabilities and 'Can think' filter → Licence dialog and download → Download states → Verify, activate for chat, set default, delete → Other models on disk → Download hosts and model folder (configuration)

**`hugging-face-chat-models` — Find chat models on Hugging Face** (3:30, ~2,000 chars, 41 catalog ids)  
Goal: Search Hugging Face for GGUF models, check them, choose a file and download it, with an access token for gated models.  
Audience: Administrator. Prerequisites: `download-chat-models`. Demo data: D2.  
Covers: `admin.ai-models.hugging-face`…, `admin.ai-models.access-tokens`…  
Steps: Open the search → Filters and result cards → Details and file choice → Gated models and the access token → Downloads

**`chat-model-runtime-settings` — Runtime settings of chat models** (4:00, ~2,280 chars, 37 catalog ids)  
Goal: Tune context length, parallel chats, memory budget, threads and per-model overrides, and see when they apply.  
Audience: Administrator. Prerequisites: `loaded-model-card`. Demo data: D2.  
Covers: `admin.ai-models.settings.runtime`…, `admin.ai-models.settings.context-length`…, `admin.ai-models.settings.threads`…, `admin.ai-models.settings.memory`…, `admin.ai-models.settings.project-models`…, `admin.ai-models.settings.active-models`… (+2 more)  
Steps: Context length and memory per chat → Parallel chats and queue → Memory budget → Threads → Per-model editor → Project-specific models → When changes apply

**`chat-answer-settings` — Chat defaults and answer settings** (3:30, ~2,000 chars, 23 catalog ids)  
Goal: Set the chat defaults: temperature, output length, history, evidence budget, retention, endpoints and reset.  
Audience: Administrator. Prerequisites: `chat-model-runtime-settings`. Demo data: D2.  
Covers: `admin.ai-models.settings`…; except `admin.ai-models.settings.runtime`, `admin.ai-models.settings.context-length`, `admin.ai-models.settings.threads`, `admin.ai-models.settings.memory`…  
Steps: Chat defaults → Temperature and output length → History turns and evidence budget → Retention of conversations and events → Endpoints → Save, reset, validation

**`ai-status-and-events` — AI status, events and notifications** (3:30, ~2,000 chars, 61 catalog ids)  
Goal: Turn the chat on, read the status section, follow the model events log and the notifications about models.  
Audience: Administrator. Prerequisites: `load-chat-model`. Demo data: D2.  
Covers: `admin.ai-models.status`…, `admin.ai-models.events`…, `admin.ai-models.event-log`…, `admin.ai-models.notifications`…, `admin.ai-models.announcements`…, `admin.ai-models.live-refresh`… (+7 more); except `admin.ai-models.status.gpu`  
Steps: Enable the AI chat → Status: default model, runtime, memory and CPU → Load default / eject all → Load phases in detail → Events page: kinds, filters, retention → Notifications


### F. Embeddings & hardware — 6 tutorials, 21 min, ~12,160 characters

**`embedding-models` — Embedding models: choose, download and use** (4:00, ~2,280 chars, 60 catalog ids)  
Goal: Pick an embedding model from the catalogue, download it, and make it the default for semantic search.  
Audience: Administrator. Prerequisites: `add-project`. Demo data: D9.  
Covers: `admin.models.models-tab.catalog`…, `admin.models.models-tab.use-dialog`…, `admin.models.models-tab.license-dialog`…, `admin.models.models-tab.change-hint`…, `admin.models.tabs`…, `admin.models.access`… (+4 more)  
Steps: Catalogue cards: badges, hardware chips, speed → Download and verify → Use this model (dialog) → Auto-index after download → Delete files

**`embedding-profiles` — Embedding profiles** (3:00, ~1,710 chars, 31 catalog ids)  
Goal: Create and edit embedding profiles and understand what changing one does to projects.  
Audience: Administrator. Prerequisites: `embedding-models`. Demo data: D9.  
Covers: `admin.models.models-tab.profiles`…, `admin.models.models-tab.profile-dialog`…  
Steps: Profiles table → Profile editor fields and validation → Changing a profile re-embeds

**`hugging-face-embedding-models` — Embedding models from Hugging Face** (4:00, ~2,280 chars, 51 catalog ids)  
Goal: Search Hugging Face for ONNX embedding models, run the checks, accept the licence and download.  
Audience: Administrator. Prerequisites: `embedding-models`. Demo data: D9.  
Covers: `admin.models.models-tab.huggingface`…  
Steps: Search and filters → Repository view and checks → Licence and download (pinned, verified) → Trial inference

**`embedding-hardware` — Embedding hardware: GPUs, DirectML and idle unload** (4:00, ~2,280 chars, 41 catalog ids)  
Goal: Choose where embeddings run, install the DirectML redistributable, set idle unload and GPU sharing with chat.  
Audience: Administrator. Prerequisites: `embedding-models`. Demo data: D9.  
Covers: `admin.models.hardware-tab`…, `config.embeddings`…; except `admin.models.hardware-tab.live-usage`, `admin.models.hardware-tab.speeds`  
Steps: Detected GPUs and default device → Device rules (integrated GPUs and fp16) → DirectML redistributable → Idle unload (default 15 min) and sharing the GPU with chat → Profile rows: planned, runs now, fallback, load now, unload

**`embedding-live-usage-and-performance` — Embedding live usage, speed and model performance** (3:20, ~1,900 chars, 34 catalog ids)  
Goal: Watch embedding models work live, read the indexing speed table and the model performance page.  
Audience: Administrator. Prerequisites: `embedding-hardware`. Demo data: D9, D6.  
Covers: `admin.models.hardware-tab.live-usage`…, `admin.models.hardware-tab.speeds`…, `monitoring.models`…  
Steps: Live usage (updates every second while in use) → Speeds: estimated vs measured (200 chunks) → Model performance KPIs and profiles → Inactive vectors

**`change-project-embedding-model` — Change the embedding model of projects** (3:00, ~1,710 chars, 32 catalog ids)  
Goal: Change the model for one, several or all projects, preview the re-embedding and confirm.  
Audience: Administrator. Prerequisites: `embedding-profiles`. Demo data: D9.  
Covers: `admin.models.projects-tab`…  
Steps: Projects tab: search and filter → Change one project → Change selected → Change all (type CHANGE ALL) → Shared model picker


### G. Developers & integrations — 4 tutorials, 14 min, ~7,700 characters

**`connect-coding-agent` — Connect a coding agent over MCP** (3:30, ~2,000 chars, 18 catalog ids)  
Goal: Connect a coding agent (local or remote MCP), see the available tools and the credentials it needs.  
Audience: Developer (any signed-in user). Prerequisites: `add-project`. Demo data: D1.  
Covers: `developers`…, `config.remote-mcp`…  
Steps: Local connection (stdio / CLI) → Remote MCP and its URL → Credentials → Tools list → Rate limit (configuration)

**`api-keys-and-api-reference` — API keys and the API reference** (3:00, ~1,710 chars, 23 catalog ids)  
Goal: Create a read-only API key, copy it once, revoke it, and try the API in the reference.  
Audience: Developer (any signed-in user). Prerequisites: `connect-coding-agent`. Demo data: D1.  
Covers: `account.api-keys`…, `api`…  
Steps: Create a key (shown once) → Keys list and revoke → Open the API reference → Try it with the session → Keys are read-only

**`oauth-clients` — OAuth clients and consent** (3:00, ~1,710 chars, 22 catalog ids)  
Goal: Register an OAuth client, see the consent screen a user approves, and the token lifetimes.  
Audience: Administrator. Prerequisites: `connect-coding-agent`. Demo data: D1.  
Covers: `admin.oauth-clients`…, `account.consent`…, `config.oauth`…  
Steps: Register a client → Connection details → Consent screen → Token lifetimes and certificates

**`plugins` — Plugins: install, approve and license** (4:00, ~2,280 chars, 52 catalog ids)  
Goal: Install or upload a plugin package, approve it by hash, manage publisher keys and licences, and see what plugins add.  
Audience: Administrator. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `admin.plugins`…, `config.plugins`…  
Steps: Plugins page overview → Install / upload a package → Approve by SHA-256 (type the plugin id) → Publisher keys → Licence panel → Analyzers, languages and embedding providers → Paid GPU placement plugins (open core)


### H. Monitoring & observability — 9 tutorials, 30 min, ~17,390 characters

**`operations-dashboard` — The operations dashboard** (3:00, ~1,710 chars, 34 catalog ids)  
Goal: Check health, KPIs, indexing, resources, storage, trends and recent errors at a glance.  
Audience: Administrator. Prerequisites: `overview-page`. Demo data: D6.  
Covers: `operations`…  
Steps: Health and open alerts → KPIs → Indexing and resources → Storage → Trends and errors → Auto-refresh (30 s)

**`system-monitor` — The system monitor and the resource indicator** (4:00, ~2,280 chars, 69 catalog ids)  
Goal: Read CPU, memory, disks, network, GPU, sensors and processes live, and the top-bar resource indicator.  
Audience: Administrator. Prerequisites: `operations-dashboard`. Demo data: D6.  
Covers: `monitoring.system`…, `layout.top-bar.resource-indicator`…, `monitoring.access`…, `monitoring.resolution`…, `monitoring`  
Steps: Resource indicator in the top bar → KPIs and status → CPU (matches the OS monitor; show Task Manager side by side) → Memory, disks, network → GPU and sensors → Processes and container

**`api-and-mcp-analytics` — API and MCP analytics** (3:30, ~2,000 chars, 61 catalog ids)  
Goal: Analyse API and MCP traffic: filters, breakdowns, latency, errors, clients and sessions.  
Audience: Administrator. Prerequisites: `system-monitor`. Demo data: D6.  
Covers: `monitoring.api`…, `monitoring.mcp`…, `monitoring.charts`…, `monitoring.time-range`…  
Steps: Time range presets and custom range → Charts and their table view → API filters and period → Request analytics view → MCP clients and sessions → Breakdowns

**`chat-analytics-and-search-quality` — Chat analytics and search quality** (3:30, ~2,000 chars, 39 catalog ids)  
Goal: See how the chat is used (without any text) and how good search is: latency, zero results, reference queries.  
Audience: Administrator. Prerequisites: `system-monitor`. Demo data: D6.  
Covers: `monitoring.chat`…, `monitoring.search`…  
Steps: Chat usage by model → Search KPIs and latency → Zero-result queries (query text only if recorded) → Reference queries → Freshness

**`reports-and-my-usage` — Reports and your own usage** (3:00, ~1,710 chars, 22 catalog ids)  
Goal: Read the reports page and your personal usage of search, chat, API and MCP.  
Audience: Any signed-in user. Prerequisites: `overview-page`. Demo data: D6.  
Covers: `reports`…, `account.usage`…  
Steps: Reports filters and scope → KPIs and per-project → My usage tabs and range

**`alerts-and-monitoring-settings` — Alerts and monitoring settings** (4:00, ~2,280 chars, 63 catalog ids)  
Goal: Set up monitoring collection, alert rules and thresholds, retention and maintenance.  
Audience: Administrator. Prerequisites: `system-monitor`. Demo data: D6.  
Covers: `admin.monitoring`…, `config.monitoring`…  
Steps: Collection → Alert rules and thresholds (0 = off) → Evaluate alerts now → Retention → Maintenance → Budgets (configuration) → Diagnostics package

**`observability-export` — Export telemetry with OpenTelemetry** (4:00, ~2,280 chars, 50 catalog ids)  
Goal: Send metrics, traces and logs to an OTLP collector, test the export and keep a local log store.  
Audience: Administrator. Prerequisites: `alerts-and-monitoring-settings`. Demo data: D8.  
Covers: `admin.observability`…  
Steps: Export: endpoint, protocol, headers, interval (confirm below 5 s) → Test → Metrics, traces, OTLP logs → Local log store and retention → Precedence of settings → Privacy

**`logs` — Read and manage logs** (3:00, ~1,710 chars, 26 catalog ids)  
Goal: Filter and search logs, open an entry, e-mail or export it, and delete logs safely.  
Audience: Administrator. Prerequisites: `observability-export`. Demo data: D6, D4.  
Covers: `admin.logs`…  
Steps: Tabs and filters → Entry details → Redaction → Live tail → Delete (type DELETE, second confirmation)

**`diagnostics` — Diagnostics** (2:30, ~1,420 chars, 20 catalog ids)  
Goal: Check the instance's configuration findings, storage, recent errors and get the diagnostics report.  
Audience: Administrator. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `admin.diagnostics`…, `config.general`…  
Steps: Header and counts → System and storage findings → Recent errors → Report download → General configuration options behind the findings


### I. Notifications — 3 tutorials, 12 min, ~6,560 characters

**`my-notifications` — Your notifications and the bell** (3:30, ~2,000 chars, 55 catalog ids)  
Goal: Use the bell, choose what you are notified about and where, and set quiet hours.  
Audience: Any signed-in user. Prerequisites: `dashboard-tour`. Demo data: D4.  
Covers: `account.notifications`…, `layout.top-bar.notifications`…  
Steps: The bell: unread, acknowledge, links → Targets (in-app, e-mail, Telegram) → Subscription matrix and locked cells → Quiet hours, time zone, language → Test

**`notification-channels` — Notification channels: e-mail, Telegram and webhooks** (4:00, ~2,280 chars, 75 catalog ids)  
Goal: Configure SMTP, Telegram and webhooks, test them and set delivery rules.  
Audience: Administrator. Prerequisites: `my-notifications`. Demo data: D4.  
Covers: `admin.notifications`…, `config.notifications`…; except `admin.notifications.event-types`, `admin.notifications.delivery-log`, `admin.notifications.behaviors`, `admin.notifications.deep-link-log`  
Steps: Channels tab: e-mail (SMTP) and test → Telegram → Webhook policy and system webhooks (dialog) → Delivery rules → Tests use the saved settings

**`notification-types-and-delivery` — Notification event types and the delivery log** (4:00, ~2,280 chars, 63 catalog ids)  
Goal: Decide which events go to which channels, read the delivery log and know the delivery rules (critical events bypass quiet hours).  
Audience: Administrator. Prerequisites: `notification-channels`. Demo data: D4, D6.  
Covers: `admin.notifications.event-types`…, `admin.notifications.delivery-log`…, `admin.notifications.behaviors`…, `admin.notifications.deep-link-log`…  
Steps: Channel policies → Type matrix (33 types) → Reset to defaults → Delivery log → Rate limits, quiet hours, critical events


### J. Users & security — 6 tutorials, 20 min, ~11,110 characters

**`users-and-roles` — Users and roles** (3:30, ~2,000 chars, 21 catalog ids)  
Goal: Create users, change roles, disable, unlock, reset passwords and know the CLI equivalents.  
Audience: Administrator. Prerequisites: `dashboard-tour`. Demo data: D3, D4.  
Covers: `admin.users`…; except `admin.users.permissions`  
Steps: Accounts table → New user → Edit role / disable → Reset password → Unlock → CLI

**`project-permissions` — Project permissions** (2:30, ~1,420 chars, 10 catalog ids)  
Goal: Grant read or manage access per project to users, roles or groups and understand the role ceiling.  
Audience: Administrator. Prerequisites: `users-and-roles`. Demo data: D3.  
Covers: `admin.users.permissions`…, `projects.id.permissions`…  
Steps: Grant form → Read vs manage, role ceiling → Groups from the identity provider → Revoke

**`two-factor-and-recovery` — Two-factor sign-in and recovery codes** (4:00, ~2,280 chars, 62 catalog ids)  
Goal: Set up an authenticator, passkey or e-mail code, save recovery codes and sign in with a second factor.  
Audience: Any signed-in user. Prerequisites: `sign-in-and-passwords`. Demo data: D1, D4.  
Covers: `account.two-factor`…, `account.recovery-codes`…, `account.recover`…, `account.profile.security`…, `account.profile.recovery-codes`…  
Steps: Set up a second factor (authenticator QR, passkey, e-mail) → Save recovery codes → Sign in with the second step → Use a recovery code → Manage methods in the profile

**`profile-and-sign-in-links` — Your profile, password and sign-in links** (2:30, ~1,420 chars, 18 catalog ids)  
Goal: Change your password and language, see your role and access, and sign in with an e-mail link.  
Audience: Any signed-in user. Prerequisites: `sign-in-and-passwords`. Demo data: D1, D4.  
Covers: `account.profile`…, `account.sign-in-link`…, `account`; except `account.profile.security`, `account.profile.recovery-codes`  
Steps: Profile: role, project access, language → Change password → Sign-in link by e-mail (15 minutes, same browser)

**`sign-in-methods-policy` — Sign-in methods policy and company sign-in** (4:00, ~2,280 chars, 36 catalog ids)  
Goal: Decide which sign-in methods and second factors are allowed, configure SMS, passkeys and external OIDC sign-in.  
Audience: Administrator. Prerequisites: `two-factor-and-recovery`. Demo data: D1.  
Covers: `admin.sign-in`…, `config.passkeys`…, `config.oidc`…, `config.data-protection`…  
Steps: Methods and requirement → SMS (only after a test) → Passkeys need HTTPS or localhost → Company sign-in (OIDC) configuration → Data protection keys

**`audit-log` — The security audit log** (3:00, ~1,710 chars, 18 catalog ids)  
Goal: Find who changed what and when: filters, details (old → new), export and retention.  
Audience: Administrator. Prerequisites: `users-and-roles`. Demo data: D3.  
Covers: `admin.audit`…  
Steps: Everything is audited → Filters → Entry details → Export (itself audited, max 100,000 rows) → Retention (Settings)


### K. Administration — 6 tutorials, 20 min, ~11,400 characters

**`system-settings` — System settings** (4:00, ~2,280 chars, 41 catalog ids)  
Goal: Walk through every system setting: indexing defaults, file types, search, graph limits, privacy and retention.  
Audience: Administrator. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `admin.settings`…  
Steps: Indexing defaults → File types and exclusions → Search defaults → Graph limits → Privacy and retention (audit cleanup needs a second confirmation) → Save, discard, restore defaults

**`database-connections` — Database connections for PostgreSQL** (4:00, ~2,280 chars, 52 catalog ids)  
Goal: Add a PostgreSQL connection for project databases, run the connector checks, install pgvector and watch the connection budget.  
Audience: Administrator. Prerequisites: `project-database`. Demo data: D5.  
Covers: `admin.database-connections`…, `account.setup.connector-checks`…, `admin.database.pgvector-guide`…  
Steps: Connection fields and TLS → Test: connector checks → pgvector setup guide → Project databases → Connection usage and budget → Defaults for new projects

**`management-database` — The management database** (3:00, ~1,710 chars, 23 catalog ids)  
Goal: See which database stores users and settings, switch it (after a restart, empty) and understand schema upgrades and backups.  
Audience: Administrator. Prerequisites: `database-connections`. Demo data: D5.  
Covers: `admin.database`…, `config.database`…; except `admin.database.pgvector-guide`  
Steps: Current database → Change database: provider and connection → Test and save (restart, empty database) → Schema upgrades and backups → CLI: contextindex migrate / backup

**`usage-statistics` — Anonymous usage statistics** (3:00, ~1,710 chars, 24 catalog ids)  
Goal: Decide whether to send anonymous usage statistics, see exactly what is sent and when.  
Audience: Administrator. Prerequisites: `first-run-setup`. Demo data: D1.  
Covers: `admin.usage-statistics`…, `config.usage-statistics`…, `layout.feature-usage`…  
Steps: Status and settings → The real JSON preview of the next report → Schedule → Delete the data

**`updates` — Updates and upgrades** (3:30, ~2,000 chars, 36 catalog ids)  
Goal: Check for updates, read what's new, download and verify an update and upgrade with a backup.  
Audience: Administrator. Prerequisites: `dashboard-tour`. Demo data: D1.  
Covers: `admin.updates`…, `config.updates`…, `release-notes.update-check-timeline`…  
Steps: Installed build → Check (off by default; no outbound connection until enabled) → Settings and notification → Download and verify (never installed automatically) → Upgrade steps and backup → Release timeline

**`configuration-file` — Configuration options outside the dashboard** (2:30, ~1,420 chars, 22 catalog ids)  
Goal: Know the options set in appsettings.json or environment variables (ContextIndex__Section__Key) and where each shows up.  
Audience: Administrator. Prerequisites: `diagnostics`. Demo data: D1.  
Covers: `config`, `config.general`, `config.database`, `config.storage`, `config.plugins`, `config.models` (+16 more)  
Steps: Where the configuration lives → General: data directory, deployment mode, public URL → Storage, Git, plugins, models → Security: OAuth, OIDC, passkeys, data protection → How Diagnostics reports problems → Each option is explained in the tutorial of its feature


### Coverage
- All 2,242 leaf entries (and every section and page above them) are covered by at least one tutorial.
- Not covered on purpose: `account.notifications.announcer`, `admin.notifications.announcer`, `admin.notifications.behaviors.settings-cache`, `admin.settings.defaults-upgrade`, `admin.updates.announcer`, `explore.entity.stale-index-notice`, `layout.top-bar.search-fallback`, `search.highlight-component`, `ui-kit`, `ui-kit.buttons`, `ui-kit.charts`, `ui-kit.data`, `ui-kit.evidence`, `ui-kit.feedback`, `ui-kit.inputs`, `ui-kit.motion`, `ui-kit.stale-index-notice`, `ui-kit.states`, `ui-kit.status`, `ui-kit.themes`.
- 12 entries are marked `uncertain` in the catalog; a tutorial must check them in the running app before saying
  them (`media catalog coverage --type tutorial`).
- The recorded sample `load-chat-model` stays as it is; the rest of the loaded-model card (idle unload, chats, uptime, per-chat
  memory, badges, live usage, every action) is the first new tutorial, `loaded-model-card`, followed by `automatic-idle-unload`.

---

## 3. Catalog ids and `data-ui-id`

Every page, section and element gets a stable id that is also put into the markup as `data-ui-id="<catalog id>"` (a later
change adds the attributes, using the `ui_anchor` hints in `features.jsonl`). The rules:

1. **Lower case, dot-separated segments of `[a-z0-9-]`.** An id is its parent's id plus one segment
   (`admin.ai-models.loaded-card.eject`).
2. **Page ids come from the route:** each literal path segment is one id segment; the root `/` is `home`.
   `/admin/ai-models` → `admin.ai-models`, `/account/two-factor/setup` → `account.two-factor.setup`, `/api/docs` → `api.docs`.
3. **Route parameters:** a parameter segment `{name}` becomes the parameter's name in kebab case:
   `/projects/{id}` → `projects.id`, `/projects/{id}/statistics` → `projects.id.statistics`, `/documents/{id}` → `documents.id`,
   `/indexing/runs/{runId}` → `indexing.runs.run-id`. An optional trailing parameter of the same page keeps the page's id
   (`/chat/{conversationId}` → `chat`, `/graph/{view}` → `graph`, `/error/{statusCode}` → `error`; all routes are listed in
   `routes`). A path segment with no page of its own becomes a section without a route (`documents`, `api`, `account`, `admin`,
   `monitoring`); when a section of the parent page fits it, that section is used (`indexing.runs` is the run history).
4. **Sections and elements get semantic names** from the visible English label or the concept (`loaded-card`, `warm-up`,
   `device`, `idle-unload`), never positions, indexes or row values.
5. **Repeated items** (one card per model, one row per project) share the id of the item template; the item's key goes into
   `data-ui-key` (e.g. `data-ui-id="admin.ai-models.loaded-card" data-ui-key="granite-3.3-2b"`).
6. **Ids are stable.** Renaming one is a change like any other: keep the old id in `renamed_from`, and update tutorials,
   screenshots and the markup in the same change. Ids fixed by the media system and its seed tutorial: `home`, `home.health`,
   `admin.ai-models`, `admin.ai-models.loaded-card`, `admin.ai-models.loaded-card.eject`, `admin.ai-models.loaded-card.warm-up`,
   `admin.ai-models.catalog.device`.
7. Configuration options without a field in the dashboard live under `config.<section>` (`ContextIndex:Section:Key`); settings
   stored in the database are written `runtime:<Class>.<Property>` in the `settings` field.

---

## 4. Demo data

| Profile | Contents |
|---|---|
| D0 | Fresh install: empty data directory, setup token from the console |
| D1 | Documentation demo data: admin account, six example projects indexed, chat enabled |
| D2 | D1 + chat-model cache (IBM Granite 3.3 2B, Qwen2.5 0.5B installed) |
| D3 | D1 + extra users (maintainer, reader), grants and an external group |
| D4 | D1 + local SMTP catcher (development mail) configured and tested |
| D5 | D1 + PostgreSQL with pgvector in a container |
| D6 | D1 + a day of monitoring and analytics history (scripted API/MCP/search/chat traffic) |
| D7 | D1 + a project with a broken folder (failed run) and a stale project |
| D8 | D1 + a local OTLP collector container |
| D9 | D1 + embedding-model cache (default model and one Hugging Face ONNX model) |

Each profile is a folder copied before every take (never reused after a take), built by a script from the documentation demo
data. Scripted traffic for D6 uses the HTTP API and MCP against the recording instance only.

---

## 5. Production schedule (ElevenLabs Starter)

Characters per cycle: 36,824; this cycle about 3,200 are used, and 10 % of each cycle is kept back for retakes. Tutorials are
voiced in priority order: first the owner's explicit wish (the complete loaded-model card and automatic idle unload), then the
paths every new user takes, then administration detail. A higher ElevenLabs plan would shorten the schedule; the plan's current
limits should be checked before deciding.

| Cycle | Characters (usable) | Tutorials | Minutes | Characters | Tutorials (in order) |
|---|---|---|---|---|---|
| 1 | 30,262 | 14 | 50 | 28,520 | `loaded-model-card`, `automatic-idle-unload`, `first-run-setup`, `dashboard-tour`, `add-project`, `search-basics`, `chat-first-question`, `chat-with-your-projects`, `connect-coding-agent`, `overview-page`, `global-search`, `gpu-acceleration`, `download-chat-models`, `indexing-jobs` |
| 2 | 33,142 | 16 | 56 | 31,950 | `embedding-models`, `explore-entities`, `impact-analysis`, `graph-explorer`, `chat-models-and-thinking`, `chat-conversations`, `project-page`, `source-folders-and-git`, `how-indexing-works`, `search-modes-and-filters`, `embedding-hardware`, `users-and-roles`, `two-factor-and-recovery`, `system-monitor`, `operations-dashboard`, `my-notifications` |
| 3 | 33,142 | 17 | 58 | 32,990 | `notification-channels`, `api-keys-and-api-reference`, `chat-model-runtime-settings`, `ai-status-and-events`, `hugging-face-chat-models`, `chat-web-search-and-privacy`, `chat-memory-options-export`, `chat-answer-settings`, `embedding-profiles`, `change-project-embedding-model`, `hugging-face-embedding-models`, `embedding-live-usage-and-performance`, `project-database`, `database-connections`, `project-structure-and-statistics`, `trace-dependencies`, `graph-evidence-and-workbench` |
| 4 | 33,142 | 19 | 58 | 32,760 | `documentation-hierarchy`, `database-table-details`, `personal-preferences`, `messages-and-confirmations`, `sign-in-and-passwords`, `profile-and-sign-in-links`, `project-permissions`, `sign-in-methods-policy`, `audit-log`, `system-settings`, `alerts-and-monitoring-settings`, `api-and-mcp-analytics`, `chat-analytics-and-search-quality`, `reports-and-my-usage`, `observability-export`, `logs`, `diagnostics`, `notification-types-and-delivery`, `oauth-clients` |
| 5 | 33,142 | 6 | 18 | 10,540 | `plugins`, `management-database`, `usage-statistics`, `updates`, `about-support-license`, `configuration-file` |

Recording and editing do not use characters and can run ahead of the voice; voice takes are generated only after the narration
text has been checked against a dry-run recording (a mute take with the planned timings), so no characters are spent twice.

---

## 6. When a feature changes: what is marked for regeneration

The media system's catalog (SQLite, built from the committed text files) stores for each feature a fingerprint of its sources,
its strings (in every language) and its settings. A check after each change compares them and marks the affected assets.

**Rule in plain words:**
1. **Direct coverage:** a tutorial, video or screenshot that covers (explains or shows) a changed feature is marked
   *needs regeneration*.
2. **Parents in the shot:** a change to an element also marks the assets that show its page or section, because the element is
   visible there (a new button on the loaded-model card changes every shot of that card). A change to a page's layout marks
   everything that shows that page.
3. **Related and dependent features:** a change to a feature marks the assets of the features listed in its `related` field
   (one step, not transitive), because they show or explain its effect (changing the idle-unload default marks the tutorials that
   show "Unloads in X if idle"). Settings work the same way: a changed default marks every feature that lists that setting.
4. **Strings:** a changed English text marks every asset that shows it; a changed translation marks only that language's
   variants (relevant for screenshots; tutorials are English).
5. **The reason is kept** as a chain ("feature X changed (sources: …) → shown in Y → covered by tutorial Z") so the person
   regenerating knows what to look at.
6. **Done again:** the asset is re-recorded or re-rendered (for a tutorial: check the narration against the change, voice only
   the lines whose text changed, record, render, run the checks in 1.7), and then confirmed (`media catalog confirm <asset>`),
   which stores the new fingerprints and clears the mark. A mark is never cleared without regenerating or an explicit
   "checked, no visible change" confirmation with a reason.
7. **New features** (ids without a tutorial) are listed by the coverage view; a feature is not done until a tutorial (and
   screenshots) cover it.

---

## 7. Tooling for this work

**Primary: C# in the existing `tools/showcase` tool (and the media tool next to it), with `Microsoft.Data.Sqlite`** for the
catalog. Reasons: the repo is .NET, so the tool can read the Razor files, `.resx` resources and options classes with the same
types and conventions as the product, run in the existing test suite, and be reviewed by the same people; `Microsoft.Data.Sqlite`
is an embedded library (no server, no third-party service); `dotnet run` works the same locally, in GitHub Actions and for AI
agents; and the catalog's validation (unique ids, parents, related ids, existing sources and resource keys) can be a unit test
that fails the build.

**Acceptable for small helpers: Python, standard library only** (`json`, `sqlite3`, `xml.etree`), as used for this catalog
(`tools/validate.py`, `merge.py`, `curriculum.py`, `report.py`). It is preinstalled on GitHub runners and convenient for one-off
transformations; no `pip install` is needed. Anything that becomes part of the regular pipeline moves to C#.

**PowerShell only for thin wrappers** (e.g. `media.ps1` calling `dotnet run`), so nothing depends on Windows. The recording
itself stays in Node (Playwright) and the composition in Remotion, as in the sample.

The catalog was first built with such helpers (not part of the repository); it is now maintained in `tools/media/catalog`
with the media tool (`media catalog import-features`, `import-tutorials`, `link --auto`, `check`, `validate`).
