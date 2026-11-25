# Media maintenance (screenshots and videos)

The documentation screenshots and the product videos are generated from the real application. This folder holds what keeps them
maintainable: the **registries** (the single source of truth about every screenshot and video), the **dependency graph** of the UI, the
**change detection** that finds exactly the screenshot variants and videos a change affects, the **regeneration planner** that runs the
generators for those and nothing else, the generated **indexes**, and the **video project** (one Remotion project with every
composition). AI agents and people follow [AGENTS.md](../../AGENTS.md) when they change the UI.

| Path | What |
|---|---|
| `screenshots/screenshots.registry.json` | every screenshot: id, description, kind, route, capture selector, step, capture call, marks, components, dependency sizes, documentation pages, videos, and per language × theme its image path, SHA-256, dependency fingerprint, date, commit and validity |
| `screenshots/SCREENSHOT_INDEX.md` | generated from the registry: screenshots by area and by component, shared components, everything that is not valid |
| `dependencies/components.json` | generated: every Razor component with its files, routes, layout, child components, types, icons, test ids, resource keys and screenshots |
| `videos/videos.registry.json` | every video composition: project and renderer, scenes, screenshots/footage/audio/strings it uses, UI it recreates, inputs with checksums, render settings, outputs per language |
| `videos/VIDEO_INDEX.md` | generated from the video registry |
| `catalog/` | the feature catalog: `media-catalog.sqlite` (the database: main data and query store, committed), `CATALOG.md` (generated, readable), `schema.sql`, `features.jsonl` (pages, sections, elements, behaviours, settings, dialogs, actions), `tutorials.jsonl`, `asset-features.jsonl` (which asset shows which feature), `feature-state.jsonl` (fingerprints), `asset-flags.jsonl` (assets that need regeneration, with the reason chain) |
| `ContextIndex.Media/` | the tool (C#, no dependencies): analysis, registries, change detection, planner, regeneration, renderer adapters, commands |
| `remotion/` | the video project: `src/compositions/<id>/` (one folder per composition), `src/shared/`, `narration/<id>/` (texts), `scripts/<id>/` (voice, timeline, stills), `recorder/<id>/` (screencast recorders), `package.json` and lockfile; `public/<id>/` (inputs) and `out/<id>/` (work files) are not in Git |

The screenshot generator itself stays in [tools/showcase](../showcase/README.md) (Playwright for .NET, the real app with demo data);
this tool drives it.

## Commands

`media <command>` stands for `dotnet run --project tools/media/ContextIndex.Media -- <command>`; the same commands run as
`dotnet run --project tools/showcase -- media <command>`, `pwsh tools/media/media.ps1 <command>` and `bash tools/media/media.sh <command>`.
Every command that writes something has `--dry-run`.

| Task | Command |
|---|---|
| Outdated, missing and failed variants (fingerprints against the working tree) | `media status [--id overview/] [--lang ar] [--theme dark] [--all]` |
| What a change affects, without generating anything | `media affected [--base main] [--head <rev> \| --head-worktree <dir>]` (default: `HEAD` against the working tree) |
| Regenerate what a change affects | `media regenerate --affected [--base main] --work <dir> --cache <dir>` |
| Regenerate outdated or failed variants | `media regenerate --outdated --work <dir> --cache <dir>` |
| Generate missing variants (new screenshots) | `media regenerate --missing --work <dir> --cache <dir>` |
| One screenshot / all screenshots of a component | `media regenerate --id overview/page …` / `media regenerate --component TopBar [--primary] …` |
| One language / one theme | add `--lang ar` / `--theme dark` to any selection |
| Everything (never the default) | `media regenerate --force-all --work <dir> --cache <dir>` |
| Everything that depends on a file | `media find-by-source src/ContextIndex.Web/Components/UI/TopBar.razor` |
| The full dependencies of one screenshot | `media deps overview/page` |
| Registry consistency | `media validate [--published]` |
| Rebuild the Markdown indexes | `media index` |
| Refresh registry, dependency graph and indexes after changing capture code | `media scan` |
| Take the runtime evidence of a capture run | `media ingest --captures <work>/docs-captures` |
| Video compositions / status / affected | `media video list [--engine]`, `media video status`, `media video affected [--base main]` |
| Render one composition (all or some languages) | `media video render feature-clip [--lang ar,de]` (writes `artifacts/media/renders`) |
| Preview a composition | `media video preview feature-clip` (Remotion Studio) or `npm run studio` in `tools/media/remotion` |
| Inputs of a composition | `npm run fetch-inputs [-- <id>]` in `tools/media/remotion`, then `media video inputs <id> [--write]` |
| After every product change (statuses, catalog, flags, gaps, indexes) | `media sync [--base main] [--strict]` |
| Effective configuration | `media config` |
| Feature catalog: database, export, validation | `media catalog build` (rebuilds `media-catalog.sqlite` and `CATALOG.md` from the text), `media catalog export` (database to text), `media catalog validate` |
| Import the feature inventory | `media catalog import-features <features.jsonl>` |
| Import the tutorial plan | `media catalog import-tutorials <tutorials.jsonl>` (fields `id`, `title`, `covers`, `status`, `steps` …) |
| Link assets to features automatically | `media catalog link --auto` (by `data-ui-id`, by route for pages, by the feature's strings in the screenshot for elements) |
| Propagate feature changes to their assets | `media catalog check [--dry-run]`, then `media catalog confirm <asset>` after regenerating it |
| Coverage (features without a tutorial, screenshot, video) | `media catalog coverage [--type tutorial]` |
| Any question as SQL | `media catalog query "SELECT … FROM feature_coverage …"` |

`regenerate` options: `--work` is the generator's work folder (data directories, clones, raw captures; the workspace, admin and
troubleshooting steps need the models step's installation in it), `--cache` the model cache (shared read-only), `--target` the checkout
of the screenshot branch (default `website/screenshots`, made by `npm run fetch-screenshots -- --worktree` in `website/`), `--metadata`
the site metadata (default `website/src/data/screenshots.json`), `--staging` the staging folder (default `<work>/media-staging`).

## How it works

### Identification

Every screenshot has a stable id `<area>/<name>`: the name of its capture call (`shots.PageAsync` / `shots.DetailAsync` in
`tools/showcase/Docs`), the site's `<Screenshot name>` and the image's file stem (`img/docs/<area>/<name>.<lang>.<theme>.webp`). A
variant is a language and a theme; the registry lists the variants each screenshot needs (`languages`, `themes`: null is every
language and theme). The languages are discovered from `src/ContextIndex.Web/UiLanguages.cs` (code and writing direction), never
listed in the tool. `scan` reads the capture code (call, selector or address, regions, method, step, the address opened before it,
the comment above it), the site metadata (marks, sizes) and the documentation pages (which page shows it, its alt text as description).

### Dependency tracking

Static analysis of the UI sources (`UiModel`), resolved per screenshot (`ShotResolver`), recomputed for any state of the repository
(working tree or a Git revision; line endings do not matter):

| Dependency | How it is found | Granularity |
|---|---|---|
| Components | a page view: the page component of its address (`@page`) and its layout; a detail view: the components whose markup carries the selector's test id, element id (also `aria-labelledby`) or classes, plus the regions' test ids and ids; when none matches, the page of the address it was captured on; then the closure over rendered child components (`<Child`, `typeof(Child)`) and used C# types | component (`.razor`, `.razor.cs`) |
| Shared components and layouts | part of the closure: a change propagates to every screenshot that renders them (the main layout with the top bar and the sidebar only for page views) | component |
| Icons | `Icons.Search` is a dependency on that member only; static classes of `const string` members are tracked member by member | member |
| Style sheets and design tokens | every rule of the global style sheets (in the shell's link order) whose selector can match the classes and data attributes of the screenshot's components (element selectors always), the scoped `.razor.css` of its components, filtered by theme (`[data-theme]`, `prefers-color-scheme`), writing direction (`[dir]`) and the desktop viewport (media queries); the effective value of every custom property the rules use, transitively, in cascade order; keyframes | rule, token, theme, direction |
| Strings | the resource keys the components use (string literals that are keys, `$"Prefix{…}"` prefixes); with runtime evidence the keys of the texts that were really in the picture; values per language with the neutral fallback | key per language |
| Fonts | the `@font-face` rules whose `unicode-range` covers the language's strings or ASCII, with their files (a Greek font only affects Greek, the Arabic font only Arabic) | face per language |
| Page scripts | top-level blocks of the shell's scripts: a block reacts to DOM hooks (data attributes, `ci-` classes) or defines a `window.ci` API; it is a dependency of the screenshots that render those hooks or call that API; a block without hooks is a dependency of every screenshot | block |
| Static files | images, flags, script modules and extra style sheets the components reference | file |
| Capture code | the capture call itself (only its screenshot) and the helper code of its file | call / file |
| Demo data and scenario | the capture engine and the inputs of the capture step (`MediaConfig.Capture.StepInputs`) | step |
| Composition | the templates and the composer: only a re-composition from the existing capture | — |
| Other sources | per screenshot in `MediaConfig.Capture.ShotSources` (the notification e-mail's HTML templates, the API reference) | file |

**Runtime evidence:** every capture also records the test ids, classes, data attributes and visible texts inside the picture
(`evidence` in the capture manifest). `media ingest` stores them in the registry: the texts are mapped back to resource keys of the
language (placeholders `{0}` match any text), which narrows the strings to the ones really shown; test ids add components that static
analysis cannot see. Screenshots without evidence use the static key set (larger, never smaller).

A variant's **fingerprint** has six short hashes: `code` (components, types, members, assets, script blocks), `style` (rules and tokens
of its theme and direction), `text` (strings of its language, direction, fonts), `data` (engine and step inputs), `capture` (call and
helper code), `compose` (templates). Comparing them tells what changed: only `compose` means re-composing; anything else means capturing
again.

### Change detection

`media affected` classifies every changed file (`git diff`, untracked files included) by the rules of `FileClassifier` (overridable
in `tools/media/media.config.json`):

- **UI sources** (components, `wwwroot`, resources, web types) and **generator code**: the fingerprints of every registered variant are
  computed in the old and the new state and compared part by part. A component that was added to or removed from a page counts, a
  translation reaches only its language (and the languages that fall back to the changed neutral value), a token of one theme only that
  theme, a right-to-left rule only right-to-left languages, a mobile-only rule nothing.
- **Backend code** (`src/**` outside the web UI: modules, core, infrastructure, API, MCP, CLI), documentation, tests, the site, CI:
  no media work, nothing is computed. *Limit:* a backend change that changes what a page displays (a new value in a report) is not
  detected; regenerate those screenshots with `--id` or `--component`.
- **Unmappable** files (web host startup and configuration, the web project file, package versions, SDK): every variant is affected
  (conservative), with the file and the reason in the report. When the change is known not to change any page (a service
  registration), `--assume-neutral <file,…>` leaves it out; say so in the commit.
- **Video sources** (`tools/media/remotion/**`): never a screenshot; only the compositions whose import closure contains the file.

`media status` compares the registry's stored fingerprints with the working tree, so it also finds changes made long ago.

### Regeneration

`media regenerate` plans the fewest generator runs that produce exactly the selected variants (grouped by capture step and action; a
selection that is not a full language × theme product is split per language, so nothing outside the selection is generated) and runs
`tools/showcase --scenario docs --docs-steps <step> --langs … --themes … --only <names>` for each. The generator writes into a
**staging folder**, never into the published images, and compares every new image with the previous one (taken from the
`docs-screenshots` branch) pixel by pixel in the browser (`--compare-with`; a channel difference above 10 of 255 counts, at most 0.05 % of
the pixels may differ). Then:

- **no meaningful visual change**: the old file and its checksum stay (`preserved`); the fingerprint is updated;
- **changed**: the new image replaces the old one in the target checkout (temporary file, then rename) and the registry gets its
  checksum (`regenerated`);
- **failed** (the generator exits with an error, or wrote no image): nothing is replaced, checksums stay, the variant is `failed`
  with the reason; the next `--outdated` run retries it;
- the rest is `skipped` (counted in the report).

The site metadata (`website/src/data/screenshots.json`) gets the sizes and marks of the regenerated variants. Commit the images on the
screenshot branch and the registry, index and metadata on the working branch (see *Storage*).

### Determinism

Chromium of the pinned `Microsoft.Playwright` package, 1200 × 900 CSS px at device scale factor 2 (a page view grows to its content,
a wide table widens the window up to 2000 px), time zone Europe/Zurich, the language's browser locale, reduced motion and disabled
animations, the product's self-hosted fonts, fresh data directories with public example repositories at pinned commits and local chat
models from the catalog, readiness checks (interactive marker, `document.fonts.ready`, the states a capture waits for) before the short
settle delay, and local paths, user and machine names replaced or refused before a capture is taken. No customer data, credentials or
keys are used; the demo installations are created and destroyed by the generator.

## Keeping media in sync

After every change to the product (and before committing it) run **`media sync`** (`--base main` for a whole branch; `--strict` makes
every gap fail; `--dry-run` writes nothing). It

1. finds the changed files (`git diff <base>`, uncommitted and untracked files included) and classifies them;
2. recomputes the status of every screenshot variant and video output against the working tree;
3. refreshes the automatic asset links, recomputes every feature's fingerprint and flags every screenshot, video and tutorial that
   covers a changed feature (or one it is shown in, or a related one) with the reason chain;
4. reports the gaps: `data-ui-id` values without a catalog entry (exit code 1), changed Razor components that no feature lists as a
   source or that carry no `data-ui-id` yet, and resource keys a language lacks (missing translations);
5. writes the registries, the catalog (JSON Lines, `media-catalog.sqlite`, `CATALOG.md`) and the indexes.

`media validate` fails on a `data-ui-id` without a catalog entry, on a database, text or Markdown that are out of sync, and on every
registry inconsistency, so CI and agents notice. **Pre-commit hook (opt-in):** `git config core.hooksPath tools/media/hooks` enables
`tools/media/hooks/pre-commit`, which runs `media sync` when the staged change touches the web UI, the screenshot generator, the video
project or the catalog, and stops the commit when sync changed files (stage them) or found gaps; `git config --unset core.hooksPath`
disables it.

**CI step** (GitHub Actions is not enabled yet; add this to the build job when it is):

```yaml
      - name: Media catalog and registries in sync
        run: |
          dotnet run --project tools/media/ContextIndex.Media -c Release -- sync --base origin/main --dry-run
          dotnet run --project tools/media/ContextIndex.Media -c Release -- validate
```

The dry run prints what a contributor still has to regenerate or catalogue; `validate` fails the job when the committed catalog, the
registries or the indexes are not what the tool would write.

## Feature catalog and tutorials

The catalog describes the product itself: every page, section, element, behaviour, setting, dialog and action (`features.jsonl`, one
JSON object per line: `id` (dotted, stable), `parent`, `kind`, `title`, `route`, `description`, `sources`, `resx`, `settings`, `api`,
`cli`, `permission`, `related`, `tutorial_notes`; further fields are kept). Assets link to the features they show or explain: screenshots
and videos automatically (a page feature by route, other features by the screenshot's primary components; a video through its
screenshots and the UI it records or recreates) or by hand (`asset-features.jsonl`); tutorials list the features they explain
(`tutorials.jsonl`: id, title, video composition, languages, status `planned`/`recorded`/`published`, `covers` (the feature ids),
steps, notes and the plan's further fields). The voice settings are in the private media production repository, which also keeps copies
of the published renders and voice notes; this repository is the source of truth.

**Tutorials** (production guide: [docs/TUTORIAL-PLAN.md](docs/TUTORIAL-PLAN.md), 73 planned tutorials) are the third asset type: narrated how-to videos, recorded from the running app (the first one is
`tutorial-load-chat-model`). They are re-recorded by hand or semi-automatically, so their status does not come from a fingerprint
alone: `media catalog check` computes every feature's fingerprint (its source files, its strings in every language by exact resource
key, and the exact definition of each settings key it lists: the options property a configuration path binds to with its type,
attributes and default, the reads through its parent property, the configured value at that path in the JSON files, and for a
`runtime:` key the property of that settings class; never every line that merely contains the key's last word, so an unrelated
`Enabled` or `Email` property elsewhere changes nothing; keys that resolve to no definition are reported as warnings), and for each changed feature it flags every asset that shows or explains that feature, the features it is
shown in (its parents up to the page) and the features related to it (both directions), with the reason chain
(`… changed (sources: …) -> shown in … -> explained by tutorial:…`). Flags stay until the asset is regenerated and confirmed with
`media catalog confirm <asset>`; meanwhile the asset's status in the database is `needs-regeneration` and the feature stays `changed`.

**Storage:** three committed forms, kept in step by the tool after every write (`scan`, `regenerate`, `baseline`, `ingest`, `index`,
`video render|adopt`, every `catalog` command that writes):

- `tools/media/catalog/media-catalog.sqlite`: the **main data and query store** (SQLite through Microsoft.Data.Sqlite, no server; any
  SQLite client or Python's `sqlite3` reads it; `media catalog query "SELECT …"` too). Marked binary in `.gitattributes`. It is written
  deterministically (fresh file, fixed page size, canonical row order, `VACUUM`, no timestamps of its own) and only replaced when its
  content changed, so rebuilding it does not change its bytes.
- the **text** (`features.jsonl`, `tutorials.jsonl`, `asset-features.jsonl`, `feature-state.jsonl`, `asset-flags.jsonl` and the two
  registries): sorted JSON Lines with the known fields in a fixed order, lossless, the **merge source**. A binary file cannot be merged:
  after a Git conflict in `media-catalog.sqlite`, take either side of the binary, resolve the conflicts in the text, then run
  `media catalog build`, which rebuilds the database and the Markdown from the text. Editing the database directly (an SQL tool) is
  possible: `media catalog export` then writes it back to the text.
- `CATALOG.md` (and the screenshot and video indexes): the **readable** form with a diffable history.

`media validate` and `media catalog validate` fail when the database, the text and the Markdown differ, and check ids, kinds, parents
(no cycles), related features, sources, links, tutorials, flags and the lossless round trip text → database → text.

**Stable UI ids:** an element of the catalog carries `data-ui-id="<catalog id>"` in the markup (never the HTML `id`, which stays for
labels and ARIA references; a repeated item adds its key in `data-ui-key`). A page's id is its route without parameters, segments joined
by dots (`/admin/ai-models` → `admin.ai-models`, `/` → `home`); sections, elements and actions nest below it
(`admin.ai-models.loaded-card.eject`). Shared components pass the attributes through (`@attributes`; `PageHeader` too). The web app's
helper is `UiCatalog` (`Components/UI/UiIds.cs`). Capture code selects by `[data-ui-id='…']` (resolution `ui-id`, the most specific); the
registry lists the ui ids in every screenshot (`uiIds`: static from the components, at run time from the picture, `media ingest`), and
`media catalog link --auto` links a screenshot to every feature whose id it shows. So far the ids are on the Overview page and its health
panel, the Local AI models page, the loaded-model card and its Eject button, the device list and the warm-up meter; the rest follows the
catalog.

## Videos

One Remotion project (`remotion/`) holds every composition; each composition has its folder in `src/compositions/<id>/`, its
registration (`index.tsx`, listed by `src/Root.tsx`) and its own static folder `public/<id>/` (the renderer gets `--public-dir`). Shared
code is in `src/shared/`. The registry entry of a composition names its scenes, the screenshots (id and variant, `{lang}` for the
render language) and footage each scene uses, the UI strings it shows, the components it recreates or records (their files), its
inputs with checksums, its render settings and its outputs per language.

| Composition | What | Languages |
|---|---|---|
| `intro-animated` | the animated intro (v5): real UI captures in a browser window, brand motion, Jesse voice-over | en |
| `intro-footage` | the recorded intro (v4): screencast footage of the running app, Jesse voice-over | en |
| `intro-narrated` | the first narrated intro (v2), Kokoro voice-over; kept for reference | en |
| `feature-clip` | a 10 s visual-only feature clip of the Overview: the page's strings and published screenshots of the language | en, de, ar |
| `tutorial-load-chat-model` | tutorial (74.6 s): a real recording of *Local AI models* with a drawn pointer, highlights, camera zoom and the Jesse voice-over; the device list of the native `<select>` is drawn by the recorder (headless Chrome draws no popup) and registered as a recreation of `ModelDeviceSelect` | en |

**Change detection:** a composition's source is the import closure of its entry (shared code reaches every composition that imports it;
files that only register compositions reach none); its inputs part covers the binary inputs' checksums, the checksums and fingerprints of
the screenshot variants it uses and the values of its strings in the language; its UI part the files of recreated or recorded
components. A regenerated screenshot therefore marks exactly the videos and languages that show it outdated, and an outdated screenshot
blocks them (`screenshots not valid`). Rendering is per composition and language; scene-level partial rendering is not implemented.

**Renderer adapters:** the registry names the renderer of every project (`renderer: remotion`); the commands only use
`IVideoRenderer` (list compositions, render one composition to a file with props, preview). Another engine (for example Revideo) is one
more adapter in `ContextIndex.Media/Videos/Renderers.cs` plus its project folder; the registry, dependency tracking and commands stay.

**Inputs:** `npm run fetch-inputs` copies every input into `public/<id>/`: binaries from the orphan branch `media-assets`, published
screenshots from `docs-screenshots`, fonts and brand marks from the repository, and generated files (`clip.json`: the UI strings of every
language). Checksums are compared with the registry.

**Narration:** the texts are in `remotion/narration/<id>/`. The main voice is Jesse (ElevenLabs `4N8zjn9tVNuDEBFWVHAq`,
`eleven_multilingual_v2`, stability 0.5, similarity 0.75, style 0, speaker boost, speed 1.0, levelled to −16 LUFS); the voices and their
settings are documented in `voice-over/README.md` of the private media production repository. `scripts/intro-footage/eleven.py` reads the
API key from the environment variable `ELEVENLABS_API_KEY` (never stored); the monthly character budget is limited, so reuse the takes on
`media-assets` (`voice-raw/`, fetched into `public/<id>/voice-raw/` with the other inputs) whenever the text has not changed. The
helper scripts read and write `public/<id>/`, `src/compositions/<id>/` and the work folder `out/<id>/`.

**Adding a composition:** a folder `src/compositions/<id>/` with `index.tsx` (registration) and the composition, listed in `src/Root.tsx`;
an entry in `videos/videos.registry.json` (scenes, screenshots, inputs, render settings, languages); `npm run fetch-inputs -- <id>`,
`media video inputs <id> --write`, `media video render <id>`, `media index`. Importing a finished project from elsewhere (for example a
tutorial made in a scratch folder): copy its sources into `src/compositions/<id>/` (shared code into `src/shared/`), its binaries to the
`media-assets` branch under `<id>/`, register it, and record an existing render with `media video adopt <id> --lang en --file <video>`.

### Remotion licence

Remotion is not free for every use. Terms as published on remotion.dev (License & Pricing, License FAQ), checked on 2026-11-24:

- **Free License:** individuals, and for-profit organisations with **up to 3 people** in total, including commercial use; non-profit
  organisations regardless of size (public-sector bodies and schools need written permission first); evaluation.
- **Company License:** required for everyone else, for example a company of 4 or more people: *Remotion for Creators* (USD 25 per seat per
  month) or *Remotion for Automators* (USD 0.01 per render, at least USD 100 per month); *Enterprise* from USD 500 per month.
- Freelancers who only deliver the finished video file do not count their client's headcount.

ContextIndex is developed by one person, so the free licence applies. Anyone who uses `tools/media/remotion` in an organisation above
the threshold must buy a Company License first (<https://www.remotion.dev/docs/license>). Remotion is a development tool of this
repository: it is not distributed with ContextIndex and therefore not listed in `THIRD-PARTY-NOTICES.md` (which lists what is shipped).
The rendered videos contain no Remotion code.

## Storage

| What | Where | Why |
|---|---|---|
| Sources, registries, indexes, dependency graph, configuration, lockfile, narration texts | main | small text, reviewed with the code |
| Documentation screenshots (WebP) | orphan branch `docs-screenshots`, `img/docs/…`, one commit per language | binaries off main; the site fetches them (`npm run fetch-screenshots`); history per language stays small |
| Video inputs (voice, footage, prepared stills) | orphan branch `media-assets` | binaries off main, versioned with their checksums in the registry, fetched by `npm run fetch-inputs` |
| Rendered videos | GitHub release `media-renders` of the private repository (assets replaced on every render), locally `artifacts/media/renders` | large files that change on every render: release assets do not grow the Git history; free on GitHub |

The private media production repository (`context-index/ContextIndex-Media-Production`) holds copies of the published renders and the
voice-over notes (`voice-over/README.md`); the sources, registries and checksums in this repository are the source of truth.

Publishing (the owner, after review): `git push origin media-assets` (new inputs) and
`gh release upload media-renders artifacts/media/renders/<file> --clobber` (renders; the first time `gh release create media-renders
--prerelease --title "Media renders" --notes "Rendered videos; registry: tools/media/videos/videos.registry.json"`). Nothing is ever
published by the tool.

## Tests

`tests/ContextIndex.UnitTests/Media/` (part of the normal unit test run): the catalog (lossless text and SQLite round trip, schema,
read-only queries, validation, automatic links, change propagation through parents and related features, persistent flags and
confirmation, strings and settings changes), component-to-screenshot mapping, shared component propagation,
language-, theme-, direction- and font-specific change detection, icons member by member, script hooks, capture-call and composition
changes, backend and video changes without screenshot work, conservative scope, missing/outdated/valid status, stable ids, obsolete
screenshots, registry validation (duplicates, paths, stale index, branch files), the Markdown index, plan accuracy (dry run = real run),
staging with preserved/regenerated/failed outcomes, pixel comparison, video dependency tracking and renderer adapters, and the real
repository (a dashboard change, a top-bar change and an Arabic translation change applied in memory). `npm test` in `tools/media/remotion`
tests the input fetcher.
