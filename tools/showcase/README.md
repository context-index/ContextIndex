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

The screenshots of the documentation site (`website/`) come from the same real application, but with **real public projects**
instead of the invented demo corpus, real local chat models and real failure states:

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Option | Effect |
|---|---|
| `--work <dir>` | Work folder: data directories, clones of the example projects. Default `artifacts/docs-screenshots` (ignored by Git). |
| `--cache <dir>` | Model cache (embedding model and the chat models, kept between runs). Default `<work>/cache`. |
| `--site <dir>` | The documentation site. Default `website`: images to `static/img/docs/<name>.<lang>.<theme>.webp`, sizes and numbered marks to `src/data/screenshots.json`. |
| `--docs-steps setup,models` | Only some parts: `setup` (first-run setup), `models` (the working installation and Local AI models), `admin`, `workspace` (both below) or `troubleshooting` (sign-in page, GPU panel with acceleration off and, with `--postgres-admin`, the connection checks of Database connections; `Docs/ShotsTroubleshooting.cs`). Without the option every step runs, in this order. Other screenshots are kept. |
| `--docs-steps admin` | The rest of the user guide and the administration pages (`Docs/DocsPartC*.cs`), on a fresh copy (`<work>/data-admin`) of the working installation of `models`, which must have run once in the same work folder. With `--postgres-admin`, temporary roles `docsc_*` give the Database connections page a saved connection; they are dropped afterwards. `CONTEXTINDEX_DOCS_VARIANTS=ar.light,ar.dark,central` limits a run to some variants (the captures of the others are kept). Combine with `--only <prefixes>` to re-render only these images. |
| `--docs-steps workspace` | The Workspace pages of the user guide (`Docs/DocsWorkspace.cs`), on the working installation of `models` itself (`<work>/data`, which it changes: run it after `admin`). `--only chat/,projects/` captures and composes only those groups. |
| `--compose-only` | Do not start the app: render the images again from the captures of the last run (`<work>/docs-captures`), for template work. `--only setup/,ai-models/card` limits it to names starting with these. |
| `--check-markers` | Like `--compose-only`, but writes nothing: checks the numbered badges of every image (rules under "Annotated" below) and lists all failures. |
| `--postgres-admin <connection string>` | A PostgreSQL superuser connection (pgvector installed). Without it, the PostgreSQL failure screenshots are skipped. |
| `--chat-models id,id` | Catalog ids of the chat models. Default `granite-3.3-2b-instruct-q4km` (1.5 GB, the default model) and `qwen2.5-0.5b-instruct-q4km` (0.5 GB, pinned to an integrated GPU when there is one). |
| `--hash-embeddings` | Offline fallback for the embedding model (not semantic). |

What it does, in isolated hosts with their own SQLite data directories (`Docs/DocsScenario.cs`):

1. **First-run setup, local mode.** The setup page, the PostgreSQL form, a validation error, and with `--postgres-admin` two failing
   servers: a role without CREATEDB (Test connection, then the refused "Test and use PostgreSQL") and a role that does not see pgvector.
   Both roles are temporary (`Docs/PostgresFixtures.cs`): nothing is uninstalled, the pgvector rows of `pg_available_extensions` are
   hidden from one role only through its `search_path`, and the roles and the schema are dropped afterwards. Roles of the same name that
   the tool did not create are never touched. The server is never stopped or reconfigured.
2. **First-run setup, central mode** with the database set by configuration: the read-only database step and the setup token field.
3. **The working installation.** Clones the example projects (`Docs/RealRepositories.cs`: eShop, OpenIddict, MudBlazor, Spring PetClinic,
   FastAPI, Gin, shallow, at pinned commits), indexes them with the real embedding model, downloads the chat models into the cache
   once, loads them on this machine's GPUs and asks three real questions at once. Captures: the model card while loading, while
   answering with a waiting question, idle with the energy-saving countdown, the second (pinned) model, the summary tiles, the GPU panel,
   the page with its status section, the per-model settings dialog and the model events page.
4. **The rest of the user guide and the administration** (`--docs-steps admin`, `Docs/DocsPartC.cs` and one file per area): a copy of
   the working installation, with state created through the real services: REST searches and MCP calls with API keys, index runs, users
   with role-like names and project grants, notification channels pointing at `example.org` hosts that do not resolve (nothing is
   sent), OAuth clients, a publisher key, audit entries from real sign-ins. Then every page of indexing, monitoring, reports, the account
   pages, models and embeddings, the developer pages and the administration, and a short-lived Central-mode host with single sign-on
   configured for the login page. The instance name is `contextindex-docs` and the machine name is refused like the user name.
5. **The user guide's Workspace part** (`--docs-steps workspace`, `Docs/DocsWorkspace.cs`), on the working installation of
   step 3: the interface (sidebar, top bar, global search, menus, collapsed sidebar, phone), Overview, Projects (list, the wizard step by
   step, the project page, Change database, statistics, usage), Search, Knowledge Explorer, Impact Analysis, the graph explorer, the AI
   chat (answers with sources, the model picker, a question waiting for a slot, answers in the background, an access request, a model
   that cannot answer), Release notes and Support. It points the source folders at this work folder's clones, turns energy-saving
   schedules off, replaces the conversations with real ones and makes real API and MCP calls first. `--only chat/,projects/` captures
   and composes only those groups.

Every screenshot is taken in English and Arabic, light and dark, in a 1200 × 900 window at device scale factor 2. The raw captures
and what the composition needs (region boxes, numbered marks, the boxes of every text run and control) go to `<work>/docs-captures`
(`Docs/DocsShots.cs`); `Docs/DocsComposer.cs` then renders each one with `templates/docs/shot.html` and encodes it as WebP (quality
80, full colour: a palette PNG would band the backdrop and the shadows; 80 is about 40 % smaller than 92 with no visible
difference). The backdrop is the theme's flat page colour with a faint regular grid; the window or the component has one hairline and one soft shadow, with 40 px on every side. The image types:

| Type | Captured with | Composition |
|---|---|---|
| Page view | `PageAsync`: the window from the top of the page, down to the end of the page or of a given element (`until`) | The page in a browser window (title bar with the address, hairline, soft shadow), 1100 CSS pixels wide. `fade`: the window runs off the bottom and fades out where the page goes on. |
| Detail view | `DetailAsync`: one element, cropped exactly | On the backdrop with 40 px on every side, at the app's own size. `pad`: the element is part of a larger surface and gets a panel of that surface's colour; `focus`: only the part around the marked regions, the cut edges fade out. |
| Annotated | `Regions` and the numbered `marks` | Up to five marks: a ring 10 px off the region's text and controls (less only where a neighbour is closer) and a light veil over the rest. Six and more: badges only. Badges never cover text (below). |

The numbered marks are also written to `src/data/screenshots.json`; the site's `<Screenshot>` component fails the build when a page
declares other numbers.

Where the badges go (`templates/docs/markers.js`; sizes in CSS pixels of the image, 1x):

1. Rows, cards and wide blocks (a marked element wider than 40 % of the capture, or one of several stacked marked elements that
   start in the same column, such as the rows of a card or a list): a gutter on the side where the rows start (left, right in
   Arabic), level with each element's first line. All badges of a column share the gutter's x. A column that starts within 48 px of
   the component's (or page's) edge gets its gutter just outside that edge, in the margin.
2. Everything else (a button, a label, a chip): right before the element on its first line, with a small gap; where that is not
   free, above it, then after it, then below it; then a gutter level with its line; then a corner of the element, over its border or
   empty padding. Badges keep 1 px of air beyond their 2 px outline from every text run and control and never touch another badge
   or cross another region's ring. Only where no such place exists may a badge cover the empty part of a large control (a card,
   a list item), never its text.
3. Never far: a badge's centre is within 28 px of its element's box (rule 2) or in a gutter level with its element's row
   (rule 1), and nearer to its own element than to the text or controls of any other marked element. There is no fallback to the
   image edge: a badge without a place, or a marked element that is not in the picture, fails the image.

After composing each image and before writing its WebP, the generator checks the rendered badges against the same rules: inside the
image, near their element or level with it in the gutter on the reading-start side (so the Arabic images are mirrored), over no
text and no other badge (outlines included). Text boxes are the capture's `texts`: `Range.getClientRects()` of every non-empty text
node plus the value or placeholder of every field (captures from before this field: the text-line-high obstacles), and the text of
the composition itself (the title bar's address). A failure stops the run with the image name and the marker number. The geometry
tests run with `node --test tools/showcase/tests/markers.test.mjs` (Node.js 24).

To check every image without writing anything (no WebP, no `screenshots.json`): `--check-markers` instead of `--compose-only`. It
composes all captures of `<work>/docs-captures` (or those of `--only`) and lists every failing image and marker at the end:

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --check-markers --work <work>
```

To review a small sample without changing the site, copy only the desired PNG captures and their `manifest.json` entries into a
separate `<sample-work>/docs-captures` folder, then run:

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --compose-only --work <sample-work> --site <sample-site>
```

Both images and metadata are written under `<sample-site>`; the existing captures, crops, dimensions, scale and WebP quality stay
the same.

Local paths: the data directories of the hosts and the clones of the example projects lie in the work folder, usually under the user
profile. Every capture, in every step, first replaces them in the page's text, field values and tooltips (both slash forms) with
`D:\ContextIndex\data` and `D:\src` (`Docs/ShownPaths.cs`), so the screenshots show the same neutral paths whatever machine and work
folder generated them; no drive mapping or special work folder is needed. A screenshot that would still show the user name, the user
profile path or the work folder is refused.

The administrator is `admin` / *Administrator*, as the setup suggests; no invented people or projects appear. A run takes about 15 to
20 minutes (most of it indexing).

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
