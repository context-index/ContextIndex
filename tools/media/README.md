<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Documentation screenshots and translations

The public catalog connects UI elements, resource keys and documentation pages with the screenshots that show them. Capture definitions live in `tools/showcase/Docs/`. The documentation site reads the published image metadata in `docs-site/src/data/screenshots.json`.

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
| Compose again from the captures already in the work folder (a run that captured but stopped before composing) | add `--compose-only` to any selection |
| The setup step's PostgreSQL screenshots | add `--postgres-admin "<connection string>"` (or `CONTEXTINDEX_DOCS_POSTGRES_ADMIN`) |
| One screenshot / all screenshots of a component | `media regenerate --id overview/page …` / `media regenerate --component TopBar [--primary] …` |
| One language / one theme | add `--lang ar` / `--theme dark` to any selection |
| Everything (never the default) | `media regenerate --force-all --work <dir> --cache <dir>` |
| Capture on the GPU instead of in software | add `--render-mode gpu` to any selection (see *Render mode*) |
| Everything that depends on a file | `media find-by-source src/ContextIndex.Web/Components/UI/TopBar.razor` |
| The full dependencies of one screenshot | `media deps overview/page` |
| Registry consistency | `media validate [--published]` |
| Rebuild the Markdown indexes | `media index` |
| Refresh registry, dependency graph and indexes after changing capture code | `media scan` |
| Take the runtime evidence of a capture run | `media ingest --captures <work>/docs-captures` |
| After every product change (statuses, catalog, flags, gaps, indexes) | `media sync [--base main] [--strict]` (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`: the pre-public gate) |
| Effective configuration | `media config` |
| Feature catalog: database, export, validation | `media catalog build` (rebuilds `media-catalog.sqlite` and `CATALOG.md` from the text), `media catalog export` (database to text), `media catalog validate` |
| Import the feature inventory | `media catalog import-features <features.jsonl>` |
| Import the tutorial plan | `media catalog import-tutorials <tutorials.jsonl>` (fields `id`, `title`, `covers`, `status`, `steps` …) |
| Link assets to features automatically | `media catalog link --auto` (by `data-ui-id`, by route for pages, by the feature's strings in the screenshot for elements) |
| Propagate feature changes to their assets | `media catalog check [--dry-run]`, then `media catalog confirm <asset>` after regenerating it |
| Coverage (features without a tutorial, screenshot, video) | `media catalog coverage [--type tutorial]` |
| Any question as SQL | `media catalog query "SELECT … FROM feature_coverage …"` |
| Browse the catalog (features, assets, flags, coverage, translations) | `media catalog view [--port 5317] [--open]` (local, read only) or `media catalog view --out <file.html>` (static report) |
| Translations: counts per language (current, stale, pending; pending documentation pages), stale ones, one key's context | `media translations status [--strict]`, `media translations stale [--lang ar]`, `media translations context <key> [--lang ar]` |
| Record the translation state and context (part of `sync`) | `media translations check [--dry-run]` |
| A stale translation still fits the new English text (after checking it) | `media translations confirm <key\|Prefix*> [--lang ar,de]` |
| Translator note | `media translations note <key> "<text>"` (`--clear` removes it) |
| Hand strings to a translator and take them back | `media translations export [--lang ar] [--pending] [--stale] [--keys Prefix*] --out <file>`, then `media translations import <file>` |
| The work list of the pre-public translation pass | `media translations export --pending --stale [--lang ar] --out <file>` (pending: keys the language lacks; with `--stale` also stale ones) |
| UI quotes of the documentation | `media translations docs [--lang ar] [--all]` (check, also unkeyed translated quotes against the English page), `media translations docs annotate [--fix] [--write]` (give quotes their key; `--fix` rewrites drifted translated quotes) |
| Glossary check | `media translations glossary [--lang ar] [--all]` |
| Features without a documentation page, pages whose features changed, missing language pages | `media docs coverage [--kind setting,dialog] [--area admin] [--all] [--out <file.md>] [--fail-on-missing] [--fail-on-stale]` |

`regenerate` options: `--work` is the generator's work folder (data directories, clones, raw captures; the workspace, admin and
troubleshooting steps need the models step's installation in it), `--cache` the model cache (shared read-only), `--target` the checkout
of the images repository (default `docs-site/screenshots`, made by `npm run fetch-screenshots` in `docs-site/`), `--metadata`
the site metadata (default `docs-site/src/data/screenshots.json`), `--staging` the staging folder (default `<work>/media-staging`).

The models step runs before all others. A run without it (for example `--retry-failed`) needs the same `--work` **and** `--cache` as
the run that made the installation: the default cache is `<work>/cache`, and the command stops at once when the installation or the
models are not there. The PostgreSQL states need `--postgres-admin` (or `CONTEXTINDEX_DOCS_POSTGRES_ADMIN`); without it they fail.
Lines such as `download ... failed (127.0.0.1:9)` in the setup step's log are intended: it points the downloads at a closed port, so
that a capture never downloads gigabytes.

## Full regeneration

Run the following in PowerShell at the product worktree root. The two workers split the nine languages and use the themes configured by the capture definitions. Each has its own work, model cache, images and site metadata. Kestrel and the mailbox allocate loopback ports. The OTLP receiver falls back to a free port when its preferred port is in use. Set `CONTEXTINDEX_DOCS_POSTGRES_ADMIN` in the parent environment for the PostgreSQL setup and failure captures.

On a Windows runner without a DPAPI logon session, set `$env:CONTEXTINDEX_SHOWCASE_EPHEMERAL_KEYS = "1"` for disposable fixture data and `$env:Logging__EventLog__LogLevel__Default = "None"` to keep diagnostics in the capture log.

Build once. Use a fresh output directory on a local NTFS volume. The two cache directories hard-link the same GPU lock so model-loading steps take turns. The 6 GiB limit below applies to the managed heap of each generator. Chromium, native model memory and GPU allocations need additional headroom.

```powershell
$ErrorActionPreference = 'Stop'
$repo = (Get-Location).Path
$run = Join-Path $repo ('artifacts/full-' + (Get-Date -Format yyyyMMdd-HHmmss))
dotnet build tools/showcase -c Release -m:2
if ($LASTEXITCODE) { throw 'Showcase build failed' }
$exe = Join-Path $repo 'tools/showcase/bin/Release/net11.0/contextindex-showcase.exe'
$sets = @('en,de,es,fr,it', 'ar,el,pt,tr')
New-Item -ItemType Directory -Path $run | Out-Null
$lease = New-Item -ItemType File -Path "$run/docs-gpu.lock"
foreach ($n in 0,1) {
    New-Item -ItemType Directory -Path "$run/$n/cache" -Force | Out-Null
    New-Item -ItemType HardLink -Path "$run/$n/cache/docs-gpu.lock" -Target $lease.FullName | Out-Null
}
$jobs = foreach ($n in 0,1) {
    Start-Job -ArgumentList $repo,$exe,"$run/$n",$sets[$n] -ScriptBlock {
        param($repo,$exe,$dir,$languages)
        Set-Location $repo
        $env:DOTNET_GCHeapHardLimit = '180000000'
        Remove-Item Env:CONTEXTINDEX_DOCS_AREAS,Env:CONTEXTINDEX_DOCS_VARIANTS -ErrorAction SilentlyContinue
        & $exe --scenario docs --langs $languages --work "$dir/work" --cache "$dir/cache" --screenshots "$dir/images" --site "$dir/site" *> "$dir/capture.log"
        if ($LASTEXITCODE) { throw "Worker $languages failed. See $dir/capture.log" }
    }
}
$jobs | Wait-Job | Out-Null
$jobs | Receive-Job -ErrorAction Stop
```

Merge into a fresh directory after both workers succeed. This checks each registered language and theme against its worker's metadata and WebP before producing the combined site metadata. The result under `merged/img/docs` uses the screenshot branch layout.

```powershell
$registry = Get-Content tools/media/screenshots/screenshots.registry.json -Raw -Encoding UTF8 | ConvertFrom-Json
$metadata = foreach ($n in 0,1) {
    Get-Content "$run/$n/site/src/data/screenshots.json" -Raw -Encoding UTF8 | ConvertFrom-Json
}
$merged = [ordered]@{}
foreach ($shot in $registry.shots) {
    $name = $shot.id
    $merged[$name] = [ordered]@{}
    foreach ($variant in $shot.variants.PSObject.Properties.Name) {
        $lang,$theme = $variant.Split('.')
        $n = if ($sets[0].Split(',') -contains $lang) { 0 } else { 1 }
        $entry = $metadata[$n].$name.$lang.$theme
        $relative = "img/docs/$name.$variant.webp"
        $src = Get-Item -LiteralPath "$run/$n/images/$relative" -ErrorAction Stop
        if (!$entry -or !$src.Length) { throw "Incomplete capture $name $variant" }
        if (!$merged[$name].Contains($lang)) { $merged[$name][$lang] = [ordered]@{} }
        $merged[$name][$lang][$theme] = $entry
        $target = Join-Path "$run/merged" $relative
        New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
        Copy-Item -LiteralPath $src.FullName -Destination $target
    }
}
[IO.File]::WriteAllText("$run/merged/screenshots.json", ($merged | ConvertTo-Json -Depth 32) + [Environment]::NewLine)
```

## Screenshots on GitHub Actions

`.github/workflows/docs-screenshots.yml` generates the screenshots on GitHub-hosted runners instead of a maintainer's PC: one job per
language and theme (nine languages × two themes = 18 jobs) runs `media regenerate` for its own variants, software rendering on
`windows-latest` (the published images were made on Windows: fonts and Arabic shaping stay the same). It is started by hand only (*Actions* → *Documentation
screenshots* → *Run workflow*, or `gh workflow run docs-screenshots.yml -f languages=ar -f themes=light`), uses no stored secrets, holds no write
permission and pushes nothing: the images and the registry are artifacts of the run. The images live in the public repository
`context-index/contextindex-docs-screenshots`, never on a branch of this one (a `git clone` would download them). Its branch `work` is
the generator's working set and has to exist before the first run (`docs-site/README.md`, "Screenshots", "Creating the branch `work`").

| Input | Meaning |
|---|---|
| `languages`, `themes` | comma lists (`all` for every language of the registry) |
| `ids` | only these screenshots; an entry ending in `/` or `-` is a prefix |
| `exclude` | screenshots to leave out, same form; `gpu` and `postgres` are the groups a hosted runner cannot take (below) |
| `selection` | `outdated` (outdated, failed and missing variants, the default) or `full` (every selected variant) |

1. **plan** checks every input against the registry or an allow-list (`scripts/ci/docs-screenshots-plan.py`) and plans the jobs.
2. **seed** runs the models step once (example projects cloned and indexed, embedding and chat models) and hands its work folder and
   the models (about 3 GB) to every job as artifacts kept for one day.
3. **shots** (one job per language and theme): checks out only its images of the branch `work` of the images repository (sparse, no token), runs `regenerate`, and uploads a
   fragment (changed images, its registry and site metadata, `regenerate.log`, the run journal). A job with failed variants is red; its
   good images are still merged, a failed variant keeps its published image (status `failed`, or `valid` when that image still fits the
   sources, as in a `full` run).
4. **merge** (`scripts/ci/docs-screenshots-merge.py`) takes the registry lines and site metadata of each fragment's language and theme,
   prints `media status` and uploads two artifacts:
   - `docs-screenshots-images` (7 days): only the images the run changed, with `manifest.json` (run, commit, checksums per language).
     Put them on the branch `work` and push it:
     `node scripts/docs-images/publish-run-images.mjs --run <run id> --repo docs-site/screenshots`. It prints the `git push` command.
   - `docs-screenshots-registry` (30 days: registry, index, site metadata): **commit those three files in a pull request into `main`**.

   Publish both, or the registry and the working set disagree and the next run compares with the wrong images.

**Not taken on hosted runners** (default `exclude`; take them on a PC with a GPU and a PostgreSQL 18 server with pgvector):

- `gpu` (114 screenshots): `ai-models/*`, `chat/*`, `system-monitor/*` and the settings, embedding and plugin pages listed in
  `scripts/ci/docs-screenshots-plan.py`. They show the machine's processor, memory and GPUs, or answers of a local model with the
  accelerator and its speed; a runner would show "no GPU". Part of the plugin, update and usage statistics pages is in the group only
  because the capture code (`DocsPartC.Developers.cs`) waits for a GPU's entry on the acceleration card before it reaches them.
- `postgres` (17 screenshots): the setup step's PostgreSQL states, `troubleshooting/checks-*`, `database-connections/*`, `projects/database` and
  `projects/change-database`. The runner image has PostgreSQL 17 without pgvector; without a server the database pages show an empty form.

**Limits** (GitHub documentation, December 2026): a standard Windows runner of a public repository has 4 CPUs, 16 GB of memory and 14 GB of
guaranteed disk; at most 20 jobs run at the same time on the Free plan, and one job may run 6 hours. The matrix runs at most 12 jobs
at a time (`max-parallel`), so that CI and releases keep runners.

**Measured** (trial of 2026-12-19, `full`, 360 screenshots per pair): seed 26 to 41 minutes (the hosted machines differ in speed), each language and theme 21 to
29 minutes with a memory peak of 46 %, merge 2 minutes; about one hour in total with 18 jobs in parallel. When a job fails for a
network reason, *Re-run failed jobs* repeats only that job and the merge (within one day, while the seed artifacts exist).

## How it works

### Identification

Every screenshot has a stable id `<area>/<name>`: the name of its capture call (`shots.PageAsync` / `shots.DetailAsync` in
`tools/showcase/Docs`), the site's `<Screenshot name>` and the image's file stem (`img/docs/<area>/<name>.<lang>.<theme>.webp`). A
variant is a language and a theme; the registry lists the variants each screenshot needs (`languages`, `themes`: null is every
language and the default themes). Every screenshot is taken in the light and the dark theme (owner decision 2026-12-04; the dark theme
is the Dark Mode plugin's), except the screenshots of ContextIndex without a dark theme, light only (`Screenshots/ScreenshotThemes.cs`,
which the generator reads too; `media.config.json` can override `screenshots.themes`, `areaThemes` and `shotThemes`). A dark variant that
was never generated is `missing` (not an error for `validate`): `media regenerate --missing --theme dark` generates them, and the site
shows the light image in the dark theme meanwhile. The languages are discovered from `src/ContextIndex.Web/UiLanguages.cs` (code and writing direction), never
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

`media status` compares the registry's stored fingerprints with the working tree, so it also finds changes made long ago.

### Regeneration

**Not per ticket** (AGENTS.md, owner decision 2026-11-26): a ticket runs `media sync`, which leaves the affected variants and videos
`outdated` and the tutorials flagged, and regenerates nothing; the pre-public pass (*Translation catalog*)
regenerates every outdated asset once, when the features have settled.

`media regenerate` plans the fewest generator runs that produce exactly the selected variants (grouped by capture step and action; a
selection that is not a full language × theme product is split per language, so nothing outside the selection is generated) and runs
`tools/showcase --scenario docs --docs-steps <step> --langs … --themes … --only <names>` for each. The generator writes into a
**staging folder**, never into the published images, and compares every new image with the previous one (as committed in
the clone of the images repository) pixel by pixel in the browser (`--compare-with`; a channel difference above 10 of 255 counts, at most 0.05 % of
the pixels may differ). Then:

- **no meaningful visual change**: the old file and its checksum stay (`preserved`); the fingerprint is updated;
- **changed**: the new image replaces the old one in the target checkout (temporary file, then rename) and the registry gets its
  checksum (`regenerated`);
- **failed** (the generator exits with an error, or wrote no image): nothing is replaced, checksums stay, the variant is `failed`
  with the reason; the next `--outdated` run retries it, or `--retry-failed` repeats only the failures of the last run;
- the rest is `skipped` (counted in the report).

The site metadata (`docs-site/src/data/screenshots.json`) gets the sizes and marks of the regenerated variants. Commit the images in the
clone of the images repository (branch `work`) and the registry, index and metadata on the working branch (see *Storage*).

The documentation site does not read that branch: its pages link the published images of the same repository, at the tag named in
`docs-site/docs-images.config.json`. Only variants that are `valid` in the registry are shown and published. Publishing a set:
`docs-site/README.md`, "Screenshots" (`scripts/check-docs-images.mjs`, `scripts/docs-images/`).

#### A run that survives a stop

A run never has to start again from the beginning, whatever stopped it (an error, Ctrl+C, a crash, a blue screen, a reboot). Every
generator run is a batch that is **committed as a whole before the next one starts**: its images are published (temporary file, flush,
rename), the site metadata and the registry are written the same way, and then one record per variant goes into the **run journal**
(`<work>/media-run/run-journal.jsonl`, JSON Lines, rewritten atomically; a damaged line is skipped and its variant is done again). Only
then are the batch's temporary files deleted. A stop therefore repeats at most the batch that was running.

| Option | What it does |
|---|---|
| (none) | a run after a finished one starts afresh (the old journal is discarded); after an unfinished one it continues by itself: variants the journal records as done for the same sources are not repeated, and a variant that failed for the same sources is reported, not repeated |
| `--resume` | insists on an unfinished run (stops with a message if there is none); alone, it selects every outdated, failed and missing variant |
| `--restart` | forgets the journal and starts from the beginning |
| `--retry-failed` | repeats only the variants the journal records as failed, within the `--id`, `--lang` and `--theme` filters |

- **One failing variant never fails the others.** A refused capture, a generator that cannot start, an image that cannot be published
  fails only its variant (or, for a generator crash, its batch); the run goes on and ends with exit code 1 and the list of failures. If
  the generator fails after it took some captures and saved its manifest, those captures are composed (`--compose-only`) and only the
  ones it did not reach fail.
- **Two runs cannot share a work folder:** `<work>/media-run/run.lock` is an exclusive open, which the operating system releases when the
  process ends however it ends, so a stale lock never has to be removed.
- **The disk does not fill up.** The staged and previous image of a variant and its raw capture are deleted as soon as the variant is
  committed (`--keep-captures` keeps the captures, the input of `--compose-only`), the generator's per-step data folders
  (`<work>/data-*`; never `<work>/data`, the models installation) when its process ends, the staging folder when the run ends.
  `--min-free-gb` (default 10; 0 turns it off) is checked on the work drive and the repository drive before every generator run: below it
  the run deletes its own temporary files, waits up to `--disk-wait-minutes` (default 30) and then stops with the journal unfinished
  (exit code 1; free some space and run again with `--resume`). `tools/showcase` is built once per process; `--no-build` skips even
  that when the caller built it.
- **Where it stands:** `media status --work <dir>` prints whether the run is unfinished and, per language, the images that are valid,
  outdated, missing or to retake next to what the run has done, failed or not attempted, plus the total and the average per variant of
  the last run (the generator works per batch, so the time of a variant is its batch's).
- **Results aside:** `--output-dir <dir> --tag <name>` copies every finished image to
  `<id with / as ->.<lang>.<theme>.<tag>.<ext>` in that folder and changes neither the published images, the registry, the site metadata
  nor the indexes; the run has its own journal (`run-journal.<tag>.jsonl`, `media status --work <dir> --tag <name>`). For timing tests
  and comparisons of two renderers.

Limit: a generator process that is killed loses the captures of its current batch (it saves its capture manifest only when it ends), so
that batch is taken again; raising that needs a change to the capture engine, which marks every screenshot outdated.

#### Render mode

`--render-mode software|gpu` says how the generator's Chromium draws. **`software`** is the default and the deterministic baseline.
**`gpu`** runs the full Chromium build (channel `chromium`) on ANGLE with GPU rasterization: Direct3D 11 on Windows, Vulkan without a
window surface on Linux (**not tested on Linux**); other platforms are refused. A GPU run never falls back silently: when Chromium's
GPU report (the data behind `chrome://gpu`) says software or says nothing, the generator stops and the variants fail. GPU pixels depend on the hardware and the driver, so two machines
need not produce identical images.

- The mode is set on the generator's process (`CONTEXTINDEX_SHOWCASE_BROWSER_ARGS`, `_BROWSER_CHANNEL`, `_REQUIRE_GPU`); a software
  run removes these variables, also when the shell has them.
- The registry records `renderer: "gpu"` per image it replaced; an entry without it is software. A **preserved** image (no meaningful
  visual change) stays the old file and keeps its renderer.
- `media status` counts the images per renderer and lists screenshots that mix them; `media validate` **warns** about each such
  screenshot. A warning, not an error: regenerating one language or theme on the GPU is a normal ticket step and must not break the build.
- A run in another render mode is a new run: an unfinished run of the other mode is not continued (`--resume` and `--retry-failed`
  stop and name the mode to use).
- With `--compose-only` use the mode the captures were taken in; the recorded renderer is the mode of the composing run.

To compare the two without touching anything published, give each run its own tag: `--render-mode gpu --output-dir <dir> --tag gpu`.

**Binding existing images without a new capture** (`media confirm`, owner decision 2026-12-05). The documentation shows only `valid`
variants; an `outdated` one appears as "An updated screenshot is being prepared". When a change cannot alter the picture (the capture
code, the composer, a `data-ui-id` attribute) and a regenerated sample shows no visual change, bind the existing images instead of
capturing every language again:

```bash
media confirm --reason "<why the change does not show>" --theme light --lang ar,de,es,fr,it,el,pt,tr [--parts capture,compose,data,code] [--dry-run]
```

Only variants with an image whose changed fingerprint parts are all in `--parts` (default `capture,compose`) get the current fingerprint;
the rest stay outdated and are listed. The images and their checksums do not change. Say in the commit which sample was checked.

### Determinism

Chromium of the pinned `Microsoft.Playwright` package, 1200 × 900 CSS px at device scale factor 2 (a page view grows to its content,
a wide table widens the window up to 2000 px), time zone Europe/Zurich, the language's browser locale, reduced motion and disabled
animations, the product's self-hosted fonts, fresh data directories with public example repositories at pinned commits and local chat
models from the catalog, readiness checks (interactive marker, `document.fonts.ready`, the states a capture waits for) before the short
settle delay, and local paths, user and machine names and the UUIDs of graphics cards replaced or refused before a capture is taken. No customer data, credentials or
keys are used; the demo installations are created and destroyed by the generator.

## Keeping media in sync

After every change to the product (and before committing it) run **`media sync`** (`--base main` for a whole branch; `--strict` makes
every catalog gap and docs quote fail, `CONTEXTINDEX_STRICT_TRANSLATIONS=1` the pending and stale translations; `--dry-run` writes nothing). It

1. finds the changed files (`git diff <base>`, uncommitted and untracked files included) and classifies them;
2. recomputes the status of every screenshot variant and video output against the working tree;
3. refreshes the automatic asset links, recomputes every feature's fingerprint and flags every screenshot, video and tutorial that
   covers a changed feature (or one it is shown in, or a related one) with the reason chain;
4. updates the translation catalog: marks the translations of changed English texts stale, clears re-translated ones, and rebuilds the
   context of every UI string (see *Translation catalog*);
5. reports the gaps: `data-ui-id` values without a catalog entry (exit code 1), changed Razor components that no feature lists as a
   source or that carry no `data-ui-id` yet, resource keys a language lacks (**pending** translations: no error, see *English only per
   ticket* below), stale translations, documentation quotes that differ from their resource text, and the number of translations without the glossary's wording;
6. writes the registries, the catalog (JSON Lines, `media-catalog.sqlite`, `CATALOG.md`, `TRANSLATIONS.md`) and the indexes.

`media validate` fails on a `data-ui-id` without a catalog entry, on a database, text or Markdown that are out of sync, on a keyed
documentation quote that differs from its resource text, and on every registry inconsistency, so CI and agents notice (a translation
state behind the resource files is a warning: the next `media sync` records it). **Pre-commit hook (opt-in):** `git config core.hooksPath tools/media/hooks` enables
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

## Catalog viewer

`media catalog view` is a read-only web view of the catalog database for maintainers (a developer tool, not part of the product: its
interface is English only and it is not translated or covered by the documentation screenshots). It opens
`tools/media/catalog/media-catalog.sqlite` read only (`--db <file>` for another one; without a database it builds one in memory from the
text) and serves one page on `http://127.0.0.1:5317/` (`--port`, `--open` starts the browser; the server binds the loopback address only,
answers only `GET` requests for `127.0.0.1`/`localhost`, and reloads the data when the database file changes). `--out <file.html>`
writes the same page as a self-contained static report instead (about 13 MB with every part embedded).

| View | What it shows |
|---|---|
| Overview | counts (features, screenshots, videos, tutorials, open flags, UI strings), coverage per kind (screenshot, tutorial, `data-ui-id`), asset status per type, the gaps (features without a screenshot, tutorial, video or any asset, markup features without `data-ui-id`, changed features, features with open flags) and the translation state per language |
| Features | the tree (pages → sections → elements → actions, by `parent`) with a coverage dot per feature, a filter by text, kind and gap; per feature its parents, children, state, `data-ui-id` (and the files that carry it), screenshots as thumbnails, videos and tutorials with status, open flags with their reason chains, sources, resource keys, settings, API, CLI, related features and tutorial notes |
| Assets | screenshots, videos and tutorials with a filter by type and status; per asset the image of the chosen variant, the language × theme matrix of the variants with their status and reason, the linked features (relation, origin, rule) and the open flags |
| Flags | the flagged assets by number of open flags, with the features that raised them |
| Translations | the keys with a filter (stale or missing in a language, with a note, with a glossary finding); per key the English text, every language's status and text (with the English text a stale translation was made for), the note and the context (placeholders, components, `data-ui-id`, features, screenshots, documentation pages, terms); the glossary with its approved forms and findings |

A search box covers features, assets and UI strings; light and dark follow the system (or the toggle), and the layout works at phone
width. The page loads nothing from the network: style sheet, script and data are inline (a content security policy forbids anything
else), and the long parts (feature details, flag reason chains, translation context and texts, glossary findings) load when a view needs
them. The data comes from the database; besides it the viewer reads the `data-ui-id` values in the markup and the resource files (the
database keeps only hashes of the translations; `--no-strings` skips them, and with them the glossary findings).

**Screenshot thumbnails** come from the images repository: `--images <dir>` (a clone, as made by
`npm run fetch-screenshots` in `docs-site/`; default `docs-site/screenshots` when it exists), or `--images-ref <rev>`, a revision of that
clone read with Git (served mode only; `--no-images` turns the images off). A static
report links the images relative to its own folder (`--images`), so keep it next to the clone; without images the viewer shows a
placeholder. The image picker in the header chooses the language and theme of the thumbnails (by default the page's theme).

## Translation catalog

**Translate every ticket immediately** (owner decision 2026-11-27, replacing *English only per ticket* of 2026-11-26;
[AGENTS.md](../../AGENTS.md)): a ticket translates its new and changed UI strings, API and CLI reference texts and documentation pages
into all eight languages in the same change, and checks its keys with `CONTEXTINDEX_STRICT_TRANSLATIONS=1`; it still regenerates no
documentation screenshots or videos. The pending mode below remains as a safety net for older keys. A key a language lacks
is **pending** (status `missing` in the catalog): the UI shows the English text (resource fallback to the neutral resources), the API
reference falls back per text, and the documentation site shows the English page. `media sync` lists pending translations per language
(`pending translations (de): …`) without failing, `media translations status` counts them with the pending documentation pages, and
`TRANSLATIONS.md` has a *Pending* column. The tests report them too (`tests/Shared/PendingTranslations.cs`: count and first keys in the
test output and as a test warning) while every existing translation still passes the quality checks. **The pre-public translation pass**
(once, before going public) translates them and regenerates the media:

1. `media translations status` (pending and stale translations, pending documentation pages per language) and the pending reports of the
   tests (CLI reference texts: `CliReferencePagesTests`);
2. `media translations export --pending --stale --lang <code> --out <file>` per language, translate with the context and the glossary,
   `media translations import <file>`; translate the pending documentation pages and CLI texts;
3. regenerate the API and CLI reference pages (`CONTEXTINDEX_API_REFERENCE_OUT`, `CONTEXTINDEX_UPDATE_CLI_DOCS=1`), the outdated
4. run every test, `media sync` and `media translations status` with `CONTEXTINDEX_STRICT_TRANSLATIONS=1`: a pending or stale
   translation (or pending page) fails again, exactly as before the pending mode.

Every UI string already has a stable id, its resource key (`SharedResource` keys by name, the keys of the API reference's sets as
`ApiDocs:Key` and `ScalarUi:Key`; the sets are `translations.resourceSets` in the configuration). The translation catalog adds what the
tests of the resource files cannot see: whether a translation still fits its English text, and where a string appears.

**Source-change staleness:** `translations.jsonl` records per key the English text the translations were made for and an 8-character
hash of every language's translation (a language has a value when its resource file of that set has the key; Arabic, for example, has no
`ScalarUi` file). On every `media sync` (and `media translations check`):

| What changed since the last run | Result |
|---|---|
| a new key | current in every language that has a value; a language without one is a pending translation (status `missing`, reported by sync, no error) |
| the English text, and a translation with it (the same change, or any time before the next run) | current |
| the English text, a translation not | **stale** in that language, with the English text it was made for (`en_was`), the date and the commit |
| a stale translation | current (re-translated) |
| the English text, back to `en_was` | current (English text restored) |
| the English text again, while a translation is stale | stays stale with its first `en_was` (the text the translation was made for) |
| a translation only | current (its hash is updated) |

`media translations confirm <key|Prefix*> [--lang …]` clears stale marks after someone checked that the translation fits the new text.
The result depends only on the recorded state and the resource files (no Git history, no network); the records were seeded from the
resource files as they were (every translation current at its English text). A stale translation is a gap of `media sync` (exit code 1
only with `CONTEXTINDEX_STRICT_TRANSLATIONS=1`) and listed in `TRANSLATIONS.md`.

**Context** (`translation-context.jsonl`, rebuilt by `media sync`): per key its placeholders and plural arguments, the components that
use it (string literals and interpolated key prefixes, as in the dependency graph), the `data-ui-id` of the innermost element around it
in the markup, the catalog features (those that list the key, those of its `data-ui-id`, else the most specific features that list one of
its components), the screenshots that show it (runtime evidence where recorded, else the static keys; the first eight and the total),
the documentation pages that quote it by key, and its glossary terms. `media translations context <key>` prints it with every
translation, its status and the note; `media translations export` writes the same per key as JSON Lines for a translator, and
`media translations import` writes the edited translations back into the resource files (one value in place, the rest of the file
byte for byte) and clears the stale marks they answer. **Notes** come from `media translations note` or, when none is set, from the
`<comment>` of the English resource entry.

**Glossary** (`glossary.jsonl`): terms with an id (`vector-space`), the English forms that identify them (whole words, any case; parts of
paths and identifiers do not count), the approved translations per language (forms found anywhere in the translation, any case, so
inflected and prefixed forms count, for example an Arabic word with its article) and keys that may use another wording (`exceptions`).
Ids are per term, not per word: grammar (cases, plurals, the Arabic dual) makes word-level ids useless. `media translations glossary`
lists the translations of texts with a term that use none of its approved forms; the context of a key names its terms. The first terms
(chat model, embedding, licence, plugin, project, repository, seat, vector space, workspace) took their approved forms from the
wording the resource files already use most.

**Documentation quotes by key:** a page quotes the product as `<span class="ci-ui" data-key="AiModelsTitle">Local AI models</span>`
(`ci-msg` for messages; `data-quote="partial"` for a part of a text). The quote must be the resource text in the page's language
(placeholders `{0}` and plural counts `#` match any text, `{0, plural, …}` any of its forms); `media validate` and `media catalog
validate` fail when a keyed quote differs or names an unknown key, so a changed English text or translation shows every page that still
quotes the old one. `media translations docs` reports the quotes per language and the keys an English page quotes that the translated
page does not quote by key (drift candidates); `media translations docs annotate --write` gives the key to every unkeyed quote whose
text is exactly one resource text of its language (equal texts: the key the English page quotes, else the user-interface key, else the
first by name; otherwise it stays unkeyed), keeping the files' line ends.

**Translated pages are checked against the English page too:** an unkeyed quote of a translated page stands for the keyed quote of the
English page it corresponds to (`DocsQuotes.Align`): a quote whose text is that key's text in the page's language (or the text of another
key with the same English text, since equal English texts can be translated differently in context) is matched wherever it is on the
page; the English quotes left over pair by position when both pages have as many quotes, and an unkeyed quote at that position whose text
is not the key's text has **drifted**. `media translations docs` reports the drifted quotes per language, and `media validate` fails on
them like on a keyed quote that differs, in all eight translated languages. `media translations docs annotate --write` also gives the
matching quotes the key of the English quote they stand for; with `--fix` it rewrites each drifted quote: a quote that is a part of the
key's text becomes `data-quote="partial"`, any other gets the key's text (texts with placeholders or markup, and quotes that are exactly
another text of the product, are left for a fix by hand).

**Storage:** like the feature catalog: the JSON Lines are the source (canonical, sorted, mergeable), `media-catalog.sqlite` has the
tables `translations` (with the hashes as JSON), `translation_stale`, `translation_context`, `glossary_terms` and `glossary_forms` and the
views `translation_languages`, `stale_translations`, `translation_status` and `translation_usage` (for example
`media catalog query "SELECT key FROM translation_usage WHERE kind = 'ui-id' AND value = 'admin.ai-models'"`), and `TRANSLATIONS.md` is
the readable summary (counts per language, every stale translation with its old and new English text, the glossary, the notes).

## Documentation coverage

Which documentation page documents which feature of the catalog is derived from the repository; `media sync` keeps it current.
`media docs coverage` reports the gaps and writes nothing (except the file of `--out`).

**Mapping** (a pair keeps its reasons as rules):

| Rule | A page documents a feature when |
|---|---|
| `quote <key>` | its English text quotes the key (`ci-ui`, `ci-msg`) and the feature carries that string or is the `data-ui-id` it appears in. A key that names more than four features counts only for those of a product page that the documentation page documents anyway |
| `setting <key>` | its text writes the configuration key (`ContextIndex:…` or `ContextIndex__…`) of a feature without UI strings |
| `screenshot <id>` | it embeds a screenshot that shows the feature |
| `front matter` | its front matter names the feature: `features: [admin.ai-models, search.*]` |
| `mapping file` | `tools/media/catalog/docs-map.jsonl` names it: `{"page": "user-guide/search", "features": ["search.results.card.title"], "note": "why"}` |
| `child <id>` | it documents something inside this page, section or dialog |

Use the front matter or the mapping file only where nothing can be derived (a control without a string of its own, a text that is data);
an unknown page or feature in either is an error of `media sync`, `media validate` and `media catalog validate`.

**Coverage** counts pages, sections, settings, dialogs and actions (`--kind` selects others; `--area admin` one part of the product).
The summary separates features described in text from those that only appear in an embedded screenshot or are covered by something
inside them.

**Changed since the page was edited:** for every feature a page's text describes, its English strings, settings and source files in the
working tree are compared with the same at the page's last commit. Changed strings or settings list the page as possibly out of date;
changed source files alone are only counted, because they often do not show. A page with uncommitted changes counts as edited; a commit
listed in `.git-blame-ignore-revs` (mechanical changes such as adding licence headers) is no edit of a page. Needs the Git history (no
shallow clone).

**Exit code:** 0, whatever is found, so that CI can adopt the gates one at a time. `--fail-on-missing`: 1 for a feature without a page,
a missing language page or an unknown name in the front matter or mapping file. `--fail-on-stale`: 1 for a page with changed strings or
settings, or an unknown name.

**Storage:** `feature-docs.jsonl` (feature, page, rules) and `docs-pages.jsonl` (every English page: missing languages, changed
features), the tables `feature_docs` and `docs_pages`, the view `docs_coverage` (for example
`media catalog query "SELECT id FROM docs_coverage WHERE kind = 'setting' AND pages = 0"`) and the section *Documentation* of
`CATALOG.md`.

## Tests

`tests/ContextIndex.UnitTests/Media/` (part of the normal unit test run): the documentation coverage (the mapping
rules, pages changed since their last edit, the stored form, the command and its exit codes in a scratch repository), the catalog viewer (summary and coverage queries on the
database, the parts, a self-contained page that keeps catalog text inside its data block, the server's routes, loopback binding and host
check, the read-only database, the command with a report and a served page), the translation catalog (staleness raised, kept with its first
English text, cleared by re-translation, by the English text returning and by confirmation; seeding; per-set languages; the context of
a key with its innermost `data-ui-id`; the glossary; keyed documentation quotes with placeholders and plural forms, their annotation
with line ends kept; the in-place resx edit; the command line in a scratch repository), the catalog (lossless text and SQLite round trip, schema,
read-only queries, validation, automatic links, change propagation through parents and related features, persistent flags and
confirmation, strings and settings changes), component-to-screenshot mapping, shared component propagation,
language-, theme-, direction- and font-specific change detection, icons member by member, script hooks, capture-call and composition
changes, backend and video changes without screenshot work, conservative scope, missing/outdated/valid status, stable ids, obsolete
screenshots, registry validation (duplicates, paths, stale index, branch files), the Markdown index, plan accuracy (dry run = real run),
staging with preserved/regenerated/failed outcomes, pixel comparison, video dependency tracking and renderer adapters, and the real
tests the input fetcher.
