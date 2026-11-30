# README showcase generator

Generates the marketing images of the README and the documentation site from the **real, running product**: it starts the web
application with a fresh SQLite data directory, seeds demo projects, takes screenshots with Playwright and renders six composition
styles, each in a light and a dark variant, to `docs/images/showcase`. Run it again whenever the UI changes.

```bash
dotnet run --project tools/showcase -c Release
```

or `pwsh tools/showcase/generate.ps1` / `bash tools/showcase/generate.sh` (same thing; arguments are passed on).

The first run downloads the default embedding model (multilingual-e5-small, 135 MB, SHA-256 verified) into the work folder's cache and
installs Chromium for Playwright if it is missing. A run takes about two to three minutes.

## Options

| Option | Effect |
|---|---|
| `--work <dir>` | Work folder: data directory, demo repositories, captures, model cache. Default `artifacts/showcase` (ignored by Git). |
| `--out <dir>` | Output folder of the PNGs. Default `docs/images/showcase`. |
| `--reuse-data` | Start the app on the existing data directory of the work folder instead of seeding a fresh one. |
| `--steps a,b` | Capture only some steps (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`); keeps the other captures. |
| `--compose-only` | Do not start the app: render the compositions from the existing captures (for template work). |
| `--only hero,bento` | Render only these compositions. |
| `--hash-embeddings` | Offline fallback: deterministic hash vectors instead of the embedding model (no download; not semantic). |
| `--cache <dir>` | Model cache. Default `<work>/cache`. |

Typical template iteration: one full run, then `--compose-only --only <name>` after each template change.

## How it works

| Step | Code |
|---|---|
| Host the real web app (`Program` of ContextIndex.Web, production environment) on a free loopback port with a fresh SQLite data directory | `DemoHost.cs` |
| Write seven demo Git repositories: generated sources per stack (C#/EF Core, SQL, React/TypeScript, Go, Python, Flutter, Markdown) plus handwritten ADRs, runbooks and code (`demo-content/`) | `Corpus/`, `demo-content/` |
| Create the projects with links, install the embedding model, index, commit two small rounds of changes and index again (throughput history) | `DemoSeeder.cs` |
| Real usage: REST searches and MCP tool calls with an API key (search latency, MCP requests on the dashboard) | `DemoSeeder.cs` |
| Screenshots with Playwright (Chromium, 1440 × 900, device scale factor 2), light and dark, English and Arabic; element crops and region boxes in `captures/manifest.json` | `Capture.cs` |
| Compositions: HTML/CSS templates rendered at 2x, then reduced to a 256-colour palette (median cut + k-means, light dithering) | `templates/`, `Composer.cs`, `PngOptimizer.cs` |

The templates use the brand colours and the product's self-hosted fonts (Space Grotesk, Inter, JetBrains Mono, Noto Sans Arabic; SIL
Open Font License) and the lockups from `docs/brand`. Shared parts: `templates/_showcase.css` and `templates/_showcase.js` (theme, capture
and magnifier bindings: `<img data-shot="dashboard">`, `data-theme="other"`, `data-zoom`).

| Composition | Template | Output |
|---|---|---|
| SaaS product hero | `hero.html` | `hero-light.png`, `hero-dark.png` |
| Device mockup (monitor and laptop) | `devices.html` | `devices-light.png`, `devices-dark.png` |
| 3D perspective stack (light, dark, Arabic) | `perspective.html` | `perspective-light.png`, `perspective-dark.png` |
| Floating UI pieces over the dashboard | `floating.html` | `floating-light.png`, `floating-dark.png` |
| Feature highlight with magnified callouts, paired with the regions by numbered badges in reading order (no connector lines across the screenshot; side-by-side tiles get their badge above the middle) | `highlight.html` | `highlight-light.png`, `highlight-dark.png` |
| Bento grid of features | `bento.html` | `bento-light.png`, `bento-dark.png` |

`README.example.md` shows them in a README section with `<picture>` light/dark sources.

## Documentation screenshots (`--scenario docs`)

The screenshots of the documentation site (`docs-site/`) come from the same real application, with real public example projects, real
local chat models and real failure states. Every screenshot exists in the nine UI languages (en, de, fr, es, it, pt, tr, el, ar), in the
light theme (ContextIndex's only theme: the dark theme is the Dark Mode plugin's), as `img/docs/<name>.<lang>.<theme>.webp` on the
orphan branch `docs-screenshots`; only the screenshots of the Dark Mode page (`dark-mode/*`) also exist in the dark theme, taken with the
plugin's documentation stand-in `Docs/DocsDarkModePlugin.cs` (the same theme id, title and colour tokens, offered to the host only during
those captures, like the UI-contribution stand-in `Docs/DocsUiPlugin.cs`). The images are WebP quality 0.80, rendered at device scale
factor 2; not in main), with its size and numbered marks in `docs-site/src/data/screenshots.json` on main. The generator writes the images
into a worktree of that branch, `docs-site/screenshots` by default (`npm run fetch-screenshots -- --worktree` in `docs-site/`;
`--screenshots <dir>` for another one); commit them there, push the branch, then commit `screenshots.json` in main.

**Prerequisites:** the .NET SDK of `global.json`; Playwright's Chromium (installed on the first capture run); a model cache for the
embedding model and the two chat models (`--cache`, about 2 GB, downloaded once); a work folder that is kept between runs (`--work`:
clones, data directories and the raw captures in `<work>/docs-captures`). `--postgres-admin "<connection string>"` adds the PostgreSQL
failure screenshots.

```bash
# all screenshots (all nine languages) into docs-site/screenshots and docs-site/src/data/screenshots.json
dotnet run --project tools/showcase -c Release -- --scenario docs --work <work> --cache <cache>
# only some languages; the images and entries of the others are kept
dotnet run --project tools/showcase -c Release -- --scenario docs --langs de --work <work-de> --cache <cache>
# some steps (setup, models, admin, workspace, troubleshooting) and only some groups
dotnet run --project tools/showcase -c Release -- --scenario docs --docs-steps workspace --only chat/,projects/list --work <work> --cache <cache>
# compose again from the captures, without starting the app (optionally into another --site)
dotnet run --project tools/showcase -c Release -- --scenario docs --compose-only --work <work>
# check the numbered markers of every image and write nothing
dotnet run --project tools/showcase -c Release -- --scenario docs --check-markers --work <work>
```

Every composed image is checked before it is written: each number beside its element (or in the start gutter of its row), never over
text or another number, never at the image edge; in the new styles each number also has its leader line, a thin line from the circle to
a small dot just outside its element (at least 6 px of line, across no text, no control, no other ring and no other marked element),
and an image whose number has no such line fails. A failure names the image, the number and its region. The capture refuses a
numbered region that is missing, hidden, zero-size, scrolled out of view or outside the crop, and a table that is cut off at the side.

**Languages and parallel runs:** `--langs de,fr` limits a run (capture, `--compose-only`, `--check-markers`) to some languages;
without it a capture run takes all nine, and a compose or check takes the languages of the work folder's captures. Only the run's
languages are written or removed. Several processes can run at once, one work folder each (e.g. one language per process): build once
(`dotnet build tools/showcase -c Release`) and start `bin/Release/net11.0/contextindex-showcase.exe` (no parallel builds). The hosts
and the mailbox take free ports; the OTLP receiver takes another port when 4317 is taken and the pages still show 4317; the temporary
PostgreSQL roles carry a suffix of the work folder (shown without it); `screenshots.json` is merged under a lock file; the model cache
(`--cache`) is shared read-only. Each process needs about 1.3 GB of work folder; the clones (`<work>/repos`) can be copied from
another work folder instead of cloned again.

**Regions** are CSS selectors; a region is its first match, or with the prefix `union:` the box around all of its matches (fields
that are explained together, such as server, port and security of a mail server). E-mail is set up against `Docs/LocalMailbox.cs`, a
local SMTP server in the role of MailDev that keeps the messages in memory (the notification e-mail is shown as received). The admin
step's areas can be limited with `CONTEXTINDEX_DOCS_AREAS` (`user guide`, `monitoring`, `developers`, `administration`, `settings`,
`observability`, or `main` for all of them; `dark-mode` and `theme-notice` for the themes; the hosts of their own: `central`, `sign-in`,
`mail`, `offline`, `cloud`), its variants with
`CONTEXTINDEX_DOCS_VARIANTS` (`en.light`, …); the other captures are kept.

**Dark captures for the product videos** (`CONTEXTINDEX_DOCS_EVERY_THEME=1`): every capture of the run is also taken in the Dark Mode
plugin's theme (with `--themes dark` only in it), with the plugin's stand-in offered to every host of the run. The documentation images
stay light; the raw dark captures (`<work>/docs-captures/<name>.<lang>.dark.png`) feed the videos (for example
`tools/media/remotion/scripts/intro-tour/prepare-assets.py`). Use a work folder and a `--site` of their own: do not publish them.

**Adding a screenshot:** add `shots.PageAsync` or `shots.DetailAsync` with the name `<area>/<shot>` and its `Regions` to the step's
capture code (`Docs/DocsScenario.cs`, `Docs/DocsPartC*.cs` or `Docs/DocsWorkspace.cs`); run that step with `--only <area>/<shot>`;
use it in the page with `<Screenshot name="<area>/<shot>" marks={[{n: 1, region: '…'}, …]} />` followed by a numbered list in the same
order, in English and in every translation (the site build fails when the marks differ from the image's).

**Styles** (`--docs-style`, `templates/docs/styles.css`): `aurora` (default, the published look: brand-tinted backdrop with film
grain, refined window frame with layered shadows, glow rings, raised teal numbers with a white ring, leader lines from gutter numbers,
frameless parts on a panel), `classic` (the earlier look: flat backdrop with a faint grid, flat numbers), `studio` (paper backdrop with
a dot grid, hairline frame, flat numbers) and `spotlight` (aurora with everything outside the explained parts dimmed). The marker geometry is the same in every style, so the placement rules and
`--check-markers` hold for all of them; the new styles also keep every ring at least 4 px inside the picture (a ring whose content
reaches the edge runs just inside it) and 8 px apart from its neighbours. `--docs-insets projects/list,…` adds zoomed close-ups of the
small marked controls of those page views under the window; `--docs-format png` writes lossless PNG instead of WebP (for reviews).

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --compose-only --work <work> --site <sample-site> --docs-style aurora --docs-format png
```

**Selective runs for the media tool** (`tools/media`, which plans and starts these runs; see its README): `--only <names>` also skips the
capture calls of the other screenshots (their captures and metadata stay as they are; the composer neither composes nor removes them),
`--themes dark` limits a run to one theme like `--langs` to languages (`dark`: the Dark Mode page's dark variants only), and `--compare-with <dir>` compares every composed image with the
previous one at the same path in that folder (pixel by pixel in the browser) and writes the result to `<screenshots>/compare.json`.
Every capture also records the test ids, classes, data attributes and visible texts inside the picture (`evidence` in
`docs-captures/manifest.json`), which `media ingest` turns into the screenshot's runtime dependencies. `dotnet run --project
tools/showcase -- media <command>` runs the media tool.

**Highlights for explainer videos** (`--docs-highlights <file.json> --out <dir>`, `Docs/DocsHighlights.cs`, `templates/docs/highlight.html`):
one element of a capture emphasised by a spotlight, a drawn ring, pulsing rings, a glow, a clicking cursor, a camera zoom and its
number, as 1920 × 1080 frames rendered deterministically (the template draws the frame for a given time; the generator steps the time)
and encoded with ffmpeg to MP4 (H.264) and WebM (VP9), optionally GIF, plus key frames as PNG. The file format is in the class
comment of `DocsHighlights`.

`scripts/` holds review helpers (side-by-side gallery, WebP to PNG, crop sheets, region geometry, the text-box test); each file starts
with its usage. Their output is never committed. The marker geometry tests run with `node --test tools/showcase/tests/markers.test.mjs`.

## What is real and what is staged

- Every screenshot is the real UI of this repository's build, with data the app computed from the demo repositories: index statistics,
  search results, the knowledge graph, run history, usage figures.
- The demo projects, people and code are invented (`Corpus/DemoProjects.cs`, `demo-content/`).
- **AI chat:** no language model is downloaded. A chat provider registered only by this tool (`ShowcaseChatBackend.cs`, model chip
  "Scripted demo answers") streams a fixed answer to the demo question; its citations point at the passages the real retrieval returned.
  For final marketing images, replace it with a real local model.
- The top bar's live resource indicator (CPU, RAM, GPU of the machine running the generator) is hidden in the screenshots, and open
  alerts (resource alerts of that machine, setup notices) are acknowledged before capturing. Support links are disabled.
- Pages that show local paths or this machine's hardware (the MCP setup card, the AI models status card) are only used as crops that
  exclude them.
