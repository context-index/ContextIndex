<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Documentation screenshots (`--scenario docs`)

**Read [LESSONS.md](LESSONS.md) first:** the mistakes made so far, what must never be in a picture, and the pilot gate every batch has to pass.

The screenshots of the documentation site (`docs-site/`) come from the same real application, with real public example projects, real
local chat models and real failure states. Every screenshot exists in the nine UI languages (en, de, fr, es, it, pt, tr, el, ar) and in
the light and the dark theme (owner decision 2026-12-04), as `img/docs/<name>.<lang>.<theme>.webp` on the orphan branch
`docs-screenshots`. ContextIndex's only theme is light; the dark theme is the Dark Mode plugin's, taken with the plugin's documentation
stand-in `Docs/DocsDarkModePlugin.cs` (the same theme id, title and colour tokens). Every host of a run with dark variants offers the
stand-in to the dark variants' browsers only (they carry the cookie `ci-docs-variant-theme=dark` and choose the dark theme before the
first page, `ci-theme` in local storage), so the light variants show ContextIndex without a dark theme, exactly as before; the Dark Mode
page (`dark-mode/*`) offers it to every variant during its captures. The screenshots of ContextIndex *without* a dark theme (the theme
switch's "Dark theme" entry, its dialog and the one-time notice; `ScreenshotThemes.LightOnly` in `tools/media`) exist in light only, and
the site shows their light image in both themes. The images are WebP quality 0.80, rendered at device scale
factor 2; not in main), with its size and numbered marks in `docs-site/src/data/screenshots.json` on main. The generator writes the images
into a worktree of that branch, `docs-site/screenshots` by default (`npm run fetch-screenshots -- --worktree` in `docs-site/`;
`--screenshots <dir>` for another one); commit them there, push the branch, then commit `screenshots.json` in main.

**Prerequisites:** the .NET SDK of `global.json`; Playwright's Chromium (installed on the first capture run); a model cache for the
embedding model and the two chat models (`--cache`, about 3 GB, downloaded once); a work folder that is kept between runs (`--work`:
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

**Chat screenshots (`chat/page`, `chat/answer`, `chat/consent`; owner decision 2026-12-16):** the answers are real, never scripted.
They come from a local llama model on the GPU, so the model chip, the accelerator (GPU name) and the speed (tokens per second) in the
stats line are the real ones.

- **Model:** IBM Granite 4.0 Micro 3B (`granite-4.0-micro-q4km`, 2.1 GB), the first entry of `DocsScenario.DefaultChatModels`. Granite
  3.3 2B was tested too and is not used: it drifts into English or garbled text in Arabic and Greek. A model that is not in
  `<cache>/chat-models/<id>/` is not downloaded by the `workspace` step: install it first (the `models` step, or copy the folder with its
  `manifest.json`; the weights never go into a git repository).
- **Questions per language:** each UI language asks its own questions (`LocalizedChatQuestions` in `Docs/DocsWorkspace.cs`), once per
  language; the conversations are created again for every language after the first.
- **Answer rules:** the catalog entry's `PromptSuffix` (`ChatModelCatalog.cs`) carries them: `{language}` is replaced with the language
  name, so the whole answer is in the UI language even when the sources are English; 3 to 5 short points, about 80 to 150 words; only
  files, functions and code that appear in the sources, cited as `[P1]`; no repeated sentence. Write the language rule with the
  placeholder, never as a fixed English sentence: an English instruction after an Arabic question pulls a small model into English.
  `RepeatPenalty = 1.1` stops loops. An answer that is too long is clipped by the page and the capture fails ("scrolled out of view").
- **Review before a regeneration:** look at the Arabic (right to left) and Greek variants first: the answer is in that language, cites
  its sources, invents no file and ends with a full sentence; the stats line reads right to left with the accelerator name left to right.
- **Machine:** one capture process at a time (a GPU lease); the chat answers use the GPU, every other page is software-rendered.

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

**Themes:** `--themes light` limits a run to the light variants (no stand-in outside the Dark Mode page: the light run of before the
dark screenshots), `--themes dark` to the dark variants; the captures of the other theme are kept. The raw dark captures
(`<work>/docs-captures/<name>.<lang>.dark.png`) also feed the product videos (for example
`tools/media/remotion/scripts/intro-tour/prepare-assets.py`); `CONTEXTINDEX_DOCS_EVERY_THEME` is no longer needed.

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

**Selective runs for the media tool** (`tools/media`, which plans and starts these runs; see its README): `--only <names>` accepts a comma-separated list of prefixes or exact names prefixed with `=` (for example `=interface/phone`). It also skips the
capture calls of the other screenshots (their captures and metadata stay as they are; the composer neither composes nor removes them),
`--themes dark` limits a run to one theme like `--langs` to languages, and `--compare-with <dir>` compares every composed image with the
previous one at the same path in that folder (pixel by pixel in the browser) and writes the result to `<screenshots>/compare.json`.
Every capture also records the test ids, classes, data attributes and visible texts inside the picture (`evidence` in
`docs-captures/manifest.json`), which `media ingest` turns into the screenshot's runtime dependencies. `dotnet run --project
tools/showcase -- media <command>` runs the media tool.

`scripts/` holds review helpers (side-by-side gallery, WebP to PNG, crop sheets, region geometry, the text-box test); each file starts
with its usage. Their output is never committed. `scripts/check-identifiers.mjs` looks for real hardware ids, addresses, paths and private
names in the capture code and, with `--captures <work>`, in the page texts of a run. Run the composition asset and marker geometry tests with `node --test tools/showcase/tests/*.test.mjs`.
