---
title: "Documentation and screenshots"
description: "How this documentation site is built, written and translated, how the Screenshot component checks its numbers, and how the screenshot generator makes the site's and the README's images from the real application."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

This site is part of the repository: the pages, the screenshots and the generator that makes them are versioned with the code, so a
change to a screen and the change to its documentation can be one pull request. This page explains how the pieces work. The short
version for writers is `docs-site/README.md`.

## The site {#the-site}

| What | Details |
|---|---|
| Generator | [Docusaurus](https://docusaurus.io/) 3 with TypeScript, in `docs-site/`. Versions are pinned exactly (`.npmrc` has `save-exact=true`) and committed with `package-lock.json`. |
| Node.js | 20 or later (`engines` in `package.json`; Node 24 is used for development). The site is the only part of the repository that needs Node. |
| Languages | The nine languages of the product (`LOCALES` in `docusaurus.config.ts`): English is the source, Arabic is right-to-left. |
| Offline | The site loads no fonts, scripts or search services from third parties; only the screenshots come from their public repository on GitHub (see [Where the images live](#where-the-images-live)). The fonts are the product's own files (bundled at build time from `src/ContextIndex.Web/wwwroot/fonts`), the search is a local index built with the site ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)), there is no analytics. |
| Indexing | `noIndex: true` while the site is a preview: search engines are asked not to index it. |
| Strictness | `onBrokenLinks`, `onBrokenAnchors`, `onDuplicateRoutes` and the Markdown link and image hooks are all `throw`: a broken link or anchor fails the build. |

### Commands {#commands}

```bash
cd docs-site
npm ci                            # once, and after package-lock.json changes
npm run start                     # English at http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar      # one other language (de, fr, es, it, pt, tr, el, ar)
npm run build -- --locale en      # build English only: fast, and checks every link
npm run build                     # all nine languages into docs-site/build
npm run serve                     # serve the build with the language switcher at http://127.0.0.1:3000/
npm run typecheck                 # TypeScript check of the configuration and components
```

The development server shows one language at a time; the built site has all of them (German at `/de/`, Arabic at `/ar/` …). Run
`npm run build -- --locale en` before every commit and the full `npm run build` before a pull request.

### Configuration {#configuration}

At the top of `docs-site/docusaurus.config.ts`:

| Setting | Meaning |
|---|---|
| `LICENSE_URL` | The target of the **License** link in the header and the footer: the published license text, `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.1). |
| `SITE_URL` | The public URL of the site, `https://docs.contextindex.ch` (GitHub Pages); environment variable `DOCS_URL` for another deployment. |
| `BASE_URL` | The base path, `/` (the site is `https://docs.contextindex.ch/`); environment variable `DOCS_BASE_URL`. |
| `LOCALES` | The languages; `localeConfigs` sets their labels, the HTML language (`de-CH` for German) and the direction (`rtl` for Arabic). |

### Structure {#structure}

| Path | Content |
|---|---|
| `docs/` | The English pages, one folder per section: `getting-started`, `installation`, `user-guide`, `administration`, `plugins`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about` |
| `sidebars.ts` | The information architecture: one sidebar per section tab, every page in reading order. A new page must be added here. |
| `i18n/<locale>/` | Translations (see [Translating pages](#translating-pages)) |
| `src/css/` | The website's look (contextindex.ch), copied 1:1: `fonts.css` (the fonts, loaded from `src/ContextIndex.Web/wwwroot/fonts`), `tokens.css` (the colour tokens, light and dark) and `site.css` (top bar and footer); `custom.css` maps the Docusaurus theme onto these tokens and styles navigation, tables, callouts, code and the `ci-ui` and `ci-msg` styles |
| `src/components/` | `Screenshot` (theme- and language-aware screenshots that check their numbered marks) and `MadeInSwitzerland` (the footer line) |
| `src/theme/` | Two theme extensions: `Navbar` (the website's top bar, the section tabs that stay visible while the page scrolls, and the search) and `Footer` (the website's footer) |
| `src/pages/` | The home page; `/docs` redirects to it |
| `src/data/screenshots.json` | Written by the screenshot generator: size, type and numbered marks of every screenshot. Never edit it by hand. |
| `screenshots/` | Ignored by Git, only for work on the screenshots: the generator's images, fetched from the branch `docs-screenshots` (see [Where the images live](#where-the-images-live)) |
| `scripts/` | Among others the checks of the screenshots, `check-screenshots.mjs` and `check-built-images.mjs`, and `fetch-screenshots.mjs` (see [Where the images live](#where-the-images-live)) |
| `static/img/brand/` | Copies of the logos from `docs/brand` |

## Writing pages {#writing-pages}

The documentation is written like the manual of a device: every screen, every control, every setting and every message, with its
cause and its solution, readable by users and by new developers.

- **Front matter**: `title` and `description`. The description is one sentence; it is also the search snippet. Use `.mdx` when the
  page imports components (the screenshots), `.md` otherwise.
- **A page per screen** in the user guide, in the order of the product's navigation: what the screen is for and where to find it, a
  screenshot with numbered marks, a numbered list that explains each number, then details, settings, messages and solutions, use
  cases and related pages. Reference pages (CLI, MCP, HTTP API) follow the code: every command, option, tool and error.
- **Quote the product exactly.** Labels come from `src/ContextIndex.Web/Resources/SharedResource.resx` (the English texts), messages
  from the code (`ServiceMessages.cs`, the resource files, the exceptions). Mark interface labels with `<span class="ci-ui">…</span>`
  and quoted messages with `<span class="ci-msg">…</span>`. Never invent behaviour, limits, defaults or messages: verify each in
  `src/` and `tests/`.
- **Admonitions**: `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger`, with a title in brackets: `:::warning[Choose now]`.
- **Headings** get explicit anchors, `## The data directory {#the-data-directory}`, so that links keep working when a heading is
  reworded or translated.
- **Links** between pages are relative Markdown links (`../troubleshooting/pgvector-not-available`, `./testing#tests`). The build fails
  on broken links and anchors.
- **Unwritten pages** keep the info box "This page is being written" and the list of what they will cover, so that the sidebar shows
  the whole plan.
- **MDX**: pages are MDX, so `{` and `<` outside code are read as JavaScript expressions and tags. Put placeholders such as `{0}`,
  `<path>` or `<plugin>` in code spans.

## The Screenshot component {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| Prop | Meaning |
|---|---|
| `name` | A screenshot of the generator, for example `setup/page`. It must exist in `src/data/screenshots.json`. |
| `alt` | The alternative text (translated with the page). |
| `marks` | The numbered marks drawn into the image, `n` from 1 in order, each with the name of its region. |
| `caption` | Optional caption below the image. |
| `width` | Optional largest display width in CSS pixels (default: the image's own width, limited by the column). |

What it does:

- It renders both theme variants and lets CSS show the one that matches the site's colour mode (`ci-only-light`, `ci-only-dark`).
- The page shows a capture in the reader’s language when the registry marks it as current and its numbered regions match `marks`. While a variant is missing, outdated or mismatched, the page shows a translated notice and keeps the caption. If an image cannot be loaded, a translated text with the alternative text takes its place.
- Each image links to its full-size file.

## The screenshot generator {#the-screenshot-generator}

All screenshots come from the **real application**: `tools/showcase` (not part of the solution) hosts the real web app of this
repository's build on a free loopback port with fresh data directories, drives it with Playwright (Chromium) and composes the images.
It has two scenarios.

### Documentation screenshots (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Option | Effect |
|---|---|
| `--work <dir>` | Work folder: data directories, clones of the example projects, the raw captures (`docs-captures`). Default `artifacts/docs-screenshots` (ignored by Git). |
| `--cache <dir>` | Model cache (the embedding model and the chat models, kept between runs). Default `<work>/cache`. |
| `--site <dir>` | The documentation site. Default `docs-site`: sizes and marks to `src/data/screenshots.json`. |
| `--screenshots <dir>` | The checkout of the branch `docs-screenshots` the images are written to (`<dir>/img/docs`). Default `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | Only some of the nine languages (`en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`). The images and JSON entries of the other languages are kept. Without the option every language runs. |
| `--docs-steps a,b` | Only some steps, run in this order: `setup`, `models`, `admin` (the rest of the user guide and the administration, on a copy of the data of `models`), `workspace` (the Workspace part of the user guide, on the data of `models`), `troubleshooting`. `admin` and `workspace` need a work folder in which `models` has run. Without the option every step runs. The captures and the JSON entries of the other steps are kept. |
| `--reuse-data` | Keep the indexed example projects of the previous run instead of indexing them again (capture and template work). |
| `--compose-only` | Do not start the app: render the images again from the last captures. `--only setup/,ai-models/card` limits it to names starting with these. |
| `--postgres-admin <connection string>` | A PostgreSQL superuser connection with pgvector installed. Without it, the PostgreSQL failure screenshots are skipped. |
| `--chat-models id,id` | Catalog ids of the chat models. Default `granite-3.3-2b-instruct-q4km` and `qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | Offline fallback for the embedding model (deterministic, not semantic). |

What is real:

- The data are **real public projects** (eShop, OpenIddict, MudBlazor, Spring PetClinic, FastAPI and Gin), cloned shallowly at
  pinned commits (`Docs/RealRepositories.cs`) and indexed with the real embedding model; the chat models are real local models; the
  failure states are real (for example a PostgreSQL role without CREATEDB). See [Example projects](../about/example-projects.md).
- PostgreSQL failures use **temporary roles** (`Docs/PostgresFixtures.cs`): nothing is uninstalled, roles of the same name that the tool
  did not create are never touched, everything it creates is dropped afterwards, and the server is never stopped or reconfigured.
- Every screenshot is taken in the nine languages of the product, light and dark, in a 1200 × 900 window at device scale factor 2.
  The UI language is switched with the culture cookie, as the language picker does; Arabic is right to left and its markers are
  mirrored.
- Several generator processes can run at the same time, each with its own `--work` folder (and so its own data directories) and its
  own `--langs`: the hosts take free loopback ports, each process has its own browser, the model cache can be shared, the PostgreSQL
  roles carry a suffix of the work folder (shown without it), and `screenshots.json` is merged under a lock file. Build the tool once
  (`dotnet build tools/showcase -c Release`) and start the processes from its output, so they do not build at the same time.
- A screenshot that would show the Windows user name, the user profile path or the work folder is **refused**
  (`Screenshot … would show '…' (a local path or the user name).`). The administrator is `admin` / *Administrator*, as the setup
  suggests; no invented people appear.

### Where the images live {#where-the-images-live}

The images are **not in main and not part of the site**: about 9,000 files (nine languages, two themes) that change with every UI change
would make every clone heavier and the site larger than GitHub Pages allows. They live in the public repository
`context-index/contextindex-docs-screenshots`, which holds only `img/docs/<name>.<lang>.<theme>.webp`, a README and the license, with one tag per
release. Every page links its images there, and the browser loads them into the page. main keeps `src/data/screenshots.json` (sizes and
marks), so the text does not jump while an image loads.

`docs-site/docs-images.config.json` is the only place that says where the images are: `repository`, `base` (the address, with the placeholders
`{repository}`, `{owner}`, `{name}` and `{tag}`) and `tags` (the tag of each version; `current` is *Next*). `src/components/imageUrl.ts`
builds every address from it.

| Command (in `docs-site/`) | Use |
|---|---|
| `npm run check-images` | Checks without a build that every page names a registered screenshot that has an image. `-- --images <dir>` compares a folder with the registered checksums, `-- --remote` looks the images up in the tags of the images repository. |
| `npm run check-built-images` | Opens five pages of the finished build in Chrome, one of them Arabic and dark, and checks that their images load. |
| `npm run check-screenshots` | Counts the screenshots each version shows, before each production build. |
| `npm run fetch-screenshots` | A copy of the generator's images (`img/docs` of the branch `docs-screenshots`) in `docs-site/screenshots/`, to look at new captures before they are published: while the folder exists, the development server shows them in *Next*. Uses the local branch when it is ahead. Options: `--remote`, `--branch`, `--depth 1`, `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | A Git worktree of the branch, for the generator: commit the new images there. |

The workflow `.github/workflows/docs-site.yml` runs the checks, builds all languages and deploys to GitHub Pages while the repository is
public. For a pull request it only builds and checks.

### Image types {#image-types}

| Type | Captured with | Composition |
|---|---|---|
| Page view | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)`: the window from the top of the page, down to the end of the page or of the element `until` | The page in a browser window (title bar with the address, hairline, soft shadow) on the backdrop of the README images, 1100 CSS pixels wide. `fade`: the window runs off the bottom and fades out where the page goes on. |
| Detail view | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)`: one element, cropped exactly | Floated on the backdrop at the app's own size with generous padding. `pad`: the element is part of a larger surface and gets a panel of that surface's colour; `focus`: only the part around the marked regions, the cut edges fade out. |
| Annotated | `regions` and `marks` of either | Up to five marks: a ring held off the region's text and controls, a number badge at its start, a light veil over the rest. Six and more: badges only, beside the start of each region. Badges never cover text, controls or other badges. |

`regions` is a list of region names and CSS selectors inside the page or element. `marks` is the list of region names to number, in
order; without it, every region is numbered in the order given.

### Adding a screenshot {#adding-a-screenshot}

1. Put the capture code in the scenario: a step method in `Docs/DocsScenario.cs` or in a file of its own in `tools/showcase/Docs/`
   (one file per area keeps parallel work apart), and register the step with one line in `RunAsync`:
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. In the step, start a host, loop over `DocsVariant.All` (the languages of the run, light and dark), open the page and call `PageAsync` or
   `DetailAsync` with a name `<area>/<shot>`, the regions and the marks. Use `data-testid` attributes or stable selectors for the
   regions.
3. Run only your step: `--docs-steps <step>`. The generator merges its entries into `src/data/screenshots.json` and leaves the others
   untouched.
4. Use the image with `<Screenshot name="<area>/<shot>" marks={…} />` and explain every number in a numbered list below it.
5. Look at the variants of each image (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) before committing them: the images in
   `docs-site/screenshots` (branch `docs-screenshots`), `screenshots.json` in main; push the branch first.

For template work, `--compose-only --only <area>/` renders the images again from the captures in seconds. The composition template is
`tools/showcase/templates/docs/shot.html`, rendered by `Docs/DocsComposer.cs` and encoded as WebP
(quality 80, full colour: a palette PNG would band the backdrop and the shadows).

### README showcase images (default scenario) {#readme-showcase-images}

Without `--scenario`, the generator makes the marketing images of the repository's README in `docs/images/showcase`:

```bash
dotnet run --project tools/showcase -c Release
```

It seeds seven **invented** demo projects (`Corpus/`, `demo-content/`: generated sources per stack plus handwritten ADRs, runbooks and
code), indexes them, makes real REST searches and MCP calls, and captures the dashboard, search, graph, Developers page, models, chat
and an Arabic page. The AI chat in these images is scripted (`ShowcaseChatBackend.cs`, model chip "Scripted demo answers"); its
citations point at the passages the real retrieval returned.

| Option | Effect |
|---|---|
| `--work <dir>` | Default `artifacts/showcase` |
| `--out <dir>` | Output folder of the PNGs. Default `docs/images/showcase` |
| `--reuse-data` | Start on the existing data directory of the work folder |
| `--steps a,b` | Capture only some steps (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`) |
| `--compose-only`, `--only hero,bento` | Render only the compositions, or only some of them |
| `--hash-embeddings`, `--cache <dir>` | As in the docs scenario |

The compositions are `hero`, `devices`, `perspective`, `floating`, `highlight` and `bento`, each as `<name>-light.png` and
`<name>-dark.png`; `tools/showcase/README.example.md` shows how a README embeds them with `<picture>` and light and dark sources. The
templates use the brand colours, the product's fonts and the lockups from `docs/brand`.

## Translating pages {#translating-pages}

English is the source. A translation is a copy of the English file at the same path under `i18n/<locale>/`:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| File | Translates |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | The pages |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | The sidebar labels |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | The header and the footer |
| `i18n/<locale>/code.json` | The texts of the React components and pages |

A page without a translation is shown in English in that language, so a language can be completed page by page. After changing the
texts of components, the navbar or the footer, refresh the JSON files with `npm run write-translations -- --locale de` (it keeps
existing translations and adds new keys with the English text).

Conventions:

- **Every language addresses the reader informally**, as the product does (see [Localization](./localization.md#translation-rules)):
  German "du" and Swiss spelling (no "ß"), Italian "tu", Spanish "tú", French "tu", Greek "εσύ"; Portuguese and Turkish keep their current
  formal register until their conversion. **Arabic**: Modern Standard Arabic.
- **Interface labels** are written exactly as the product shows them in that language: take them from
  `SharedResource.<lang>.resx`, so the documentation matches the screen.
- Keep code, commands, identifiers, configuration keys, file names, URLs, front matter keys, component props (`name`, `region`),
  heading anchors, admonition types and the Markdown structure unchanged. Translate `title`, `description`, `alt`, `caption`, the
  admonition titles and the text.
- Review every translation: structure intact, links and anchors working (`npm run build` checks them), nothing added or left out.

## Versions {#versions}

The site keeps one version of the documentation per minor release (0.9, 0.10, …). `/docs/…` is the latest release, `/docs/0.9/…` an older one and `/docs/next/…` the pages on `main` (*Next*). The version menu below the top bar switches between them and stays on the same page when both versions have it. As long as no version is cut, the site has no versions and `/docs` is `main`.

- **What you edit** is always `main`: `docs/` and `i18n/<code>/docusaurus-plugin-content-docs/current/`. A cut version is a frozen copy; change it only to correct an error in a published release, and change `main` as well.
- **Cutting** happens once per release, in the pull request with its release notes ([Cutting the documentation version](./contributing.md#documentation-version)): `npm run docs-version -- cut <release>` copies the pages, the translations, the sidebars and the screenshots the pages show. A later release of the same minor (a beta, the stable release, a patch) updates that copy.
- **Components** (`src/components`, `src/theme`) are shared by all versions, because a cut version is not built from its own source: keep their properties backward compatible.
- **Screenshots** are not part of the site, so a version adds only its pages. `docs-images.config.json` names the tag of the images repository each version shows; a version keeps its images when those of `main` change.
- **Size.** GitHub Pages accepts a site of up to 1 GB. Every build prints where the bytes are and fails above 950 MB (`DOCS_MAX_SITE_MB`); build fewer versions then (`DOCS_ONLY_VERSIONS`, a comma-separated list; `current` is *Next*).
- **The application** opens the pages of its own version (`ContextIndex:Documentation:Version` changes that; [Configuration reference](../administration/configuration-reference#documentation)).

## Upgrading Docusaurus {#upgrading-docusaurus}

Upgrade deliberately: choose versions that are at least two weeks old, change `package.json`, run `npm install`, `npm run build`, and
check the pages in light, dark and Arabic.

## Related pages {#related-pages}

- [Design system](./design-system.md): the product's tokens, fonts and brand that the site reuses.
- [Localization](./localization.md): the product's translations.
- [Contributing and releases](./contributing.md).
- [Example projects](../about/example-projects.md).
