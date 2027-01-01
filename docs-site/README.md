<!-- Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026-2027 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# ContextIndex documentation site

The user, administrator and developer documentation of ContextIndex, built with [Docusaurus](https://docusaurus.io/) 3 (TypeScript),
in the nine languages of the product. English is the source; the other languages are translations of it.

The repository's `README.md` stays separate (pitch, screenshots, quick install). The developer notes that used to be in `docs/` at the
repository root now live in this site; the files left in `docs/` are one-line pointers kept because code, scripts or product texts name
them.

## Requirements

- Node.js 20 or later (Node 24 is used for development). The site is the only part of the repository that needs Node.
- The site loads no fonts, scripts or search services from third parties. Two things come from outside: the screenshots, from their
  public repository on GitHub (see [Screenshots](#screenshots)), and the intro video on the home page, from YouTube
  (`youtube-nocookie.com`) only after a click. Fonts are the product's own
  files (`src/ContextIndex.Web/wwwroot/fonts`, bundled at build time), search is a local index built with the site
  ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)).

## Preview

```bash
cd docs-site
npm ci
npm run start                    # English, http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar     # one other language (de, fr, es, it, pt, tr, el, ar); Arabic is right-to-left
```

The development server shows one language at a time. To preview the finished site with **all languages** and the language switcher:

```bash
npm run build                    # all nine languages into docs-site/build; fails on broken links
npm run serve                    # http://127.0.0.1:3000/ (German at /de/, Arabic at /ar/, ...)
```

`npm run build -- --locale en` builds a single language, which is faster while writing.

## Structure

| Path | Content |
|---|---|
| `docs/` | The English pages, one folder per section: `getting-started`, `installation`, `user-guide`, `administration`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about`. |
| `sidebars.ts` | The information architecture: every section and page in reading order. Add new pages here. |
| `i18n/<locale>/` | Translations: `docusaurus-plugin-content-docs/current/` (pages), `code.json` (texts of the React components, the top bar and the footer), `docusaurus-theme-classic/navbar.json` (the section tabs), `docusaurus-plugin-content-docs/current.json` (sidebar labels). |
| `src/css/` | The look of contextindex.ch. `fonts.css`, `tokens.css` and `site.css` are the website's fonts, design tokens, top bar, section tabs and footer, copied 1:1 (change them together with the website and the performance site); `custom.css` maps Docusaurus' Infima theme onto those tokens and restyles the pages: sidebar, table of contents, article type, links, code, tables, admonitions, cards, search, pagination, focus, motion, right-to-left. |
| `src/components/` | `Screenshot` (theme- and language-aware screenshots; checks their numbered callouts against the page), `MadeInSwitzerland` (the website's footer line with the inline SVG heart and Swiss flag), `siteLinks.ts` (the addresses of the website and the performance site, the languages and flags of the language menu), `imageUrl.ts` (the addresses of the screenshots, built only here), `themeChoice.ts` (the theme choice shared with the other sites, see below). |
| `src/clientModules/` | `themeSync.ts`: keeps the theme menu's choice and adds it to the links to the other contextindex.ch sites. |
| `src/theme/` | Two replaced theme components. `Navbar`: the website's top bar (logo, Home, How it works, Performance, Docs, the language menu, the theme menu), the documentation's sections as a row of section tabs below it (from `themeConfig.navbar.items`) with the search, and the menu on narrow screens. `Footer`: the website's footer. |
| `src/pages/` | The home page, and `/docs`, which leads to the getting-started page (the build also writes `docs/index.html` for `/docs/`). |
| `docs-images.config.json` | Where the screenshots are: the images repository, its address and the tag of each version. See "Screenshots". |
| `src/data/screenshots.json` | Written by the screenshot generator: size, type and numbered marks of every screenshot. Do not edit by hand. |
| `screenshots/` | Ignored by Git, only for work on the screenshots: the generator's images, a clone of the branch `work` of the images repository (`img/docs/<name>.<lang>.<theme>.webp`). Building and previewing the site do not need it. |
| `scripts/` | `fetch-screenshots.mjs` (the generator's images into `screenshots/`), `check-screenshots.mjs` (reports how many variants each version shows before each build), `check-built-images.mjs` (the screenshots of the built pages in a browser), `docs-version.mjs` (the release step of the versions), `docs-versions.cjs` (their layout), `compress-search-index.mjs` with `search-index-loader.cjs`, `check-site-size.mjs` (see [Versions](#versions)). |
| `versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` | The cut versions of the documentation; absent until the first release is cut. See [Versions](#versions). |
| `static/img/brand/` | Copies of the logos from `docs/brand`. |
| `static/img/flags/` | The nine flags of the language menu (flag-icons, MIT, the same files as the product and the website). |

**One top bar for the three sites.** The top bar and the footer are the website's (contextindex.ch), copied 1:1 like the performance
site does: the same markup, CSS, logo, items, language menu, theme menu and phone layout, with Docs as the active item. Home, How it
works and Performance link to the website and the performance site in the page's language (`WEBSITE_ORIGIN` and `PERFORMANCE_ORIGIN`
point a staging build at the staging hosts). Change them together with the website's header. The **License** link of the footer opens
the published license text, `LICENSE.md` on the repository's main branch (`LICENSE_URL` at the top of `docusaurus.config.ts`).

**One theme choice for the sites.** The theme menu offers Light, Dark and System (the default); Docusaurus applies the theme. The
website, the performance report and the account pages keep the choice in the cookie `ci-theme` (`light`, `dark` or `system`,
`Domain=contextindex.ch`). The documentation shares it (`src/components/themeChoice.ts`):

- On `contextindex.ch` or a subdomain (such as `docs.contextindex.ch`) it reads and writes that cookie like the other sites do.
- Opened with `?ci-theme=light|dark|system`, it applies and keeps the choice and removes the parameter from the address before the
  first paint (a script in the page's head).
- Its links to the other sites carry `?ci-theme=<choice>` once the reader has chosen (or a choice arrived), so the choice also travels
  from a host that cannot read the cookie (a mirror, or the former GitHub Pages address). Without a choice the links carry nothing and the other site keeps its own.

## Writing pages

The documentation is written like the manual of a device: every control of a screen, every setting and every message, with its
cause and its solution, readable by users and by new developers.

- **Front matter**: `title` and `description` (one sentence; it is the search snippet). Use `.mdx` when the page uses components.
- **A page per screen** in the user guide, in the order of the product's navigation. Start with what the screen is for and where to
  find it, then a screenshot with numbered callouts and a numbered list that explains each number, then details, messages and
  solutions, use cases and related pages.
- **Quote the product exactly.** Take labels from `src/ContextIndex.Web/Resources/SharedResource.resx` and messages from the code
  (`ServiceMessages.cs`, the resx). Mark UI labels with `<span class="ci-ui">…</span>` and quoted messages with
  `<span class="ci-msg">…</span>`, and name the resource key: `<span class="ci-ui" data-key="AiModelsTitle">Local AI models</span>`
  (`data-quote="partial"` when the quote is a part of the text). A keyed quote must be the resource text in the page's language;
  `media validate` fails when it differs, so a changed label shows every page that still quotes the old one
  (`tools/media/README.md`, "Translation catalog"). `media translations docs annotate --write` adds the key to every quote whose text
  is exactly one resource text.
- **Admonitions**: `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger` with a title in brackets, for example
  `:::warning[Choose now]`.
- **Unwritten pages** keep the info box "This page is being written" and the list of what they will cover.
- **Links** between pages are relative Markdown links (`../troubleshooting/pgvector-not-available`). The build fails on broken links
  and anchors.
- **Screenshots**:

  ```mdx
  import Screenshot from '@site/src/components/Screenshot';

  <Screenshot
    name="ai-models/card-pinned"
    alt="A second model pinned to the integrated GPU"
    marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
  />
  ```

  `name` is a screenshot of the generator. The images are finished compositions: the numbered highlights are drawn in by the
  generator, which also decides which regions are numbered (`tools/showcase/Docs/DocsScenario.cs`). `marks` repeats those numbers
  for the reader of the source. The page displays a capture when the registry marks that language and theme valid and its
  numbered regions match the page. Otherwise readers see a translated availability notice and the original caption. An image that
  cannot be loaded is replaced by a translated text with its `alt` text. Every screenshot has a light and a dark capture: the dark site theme shows the dark
  capture, and the light one while there is no usable dark capture (not generated yet, not valid, or its marks differ from the page);
  the few screenshots of ContextIndex without a dark theme are light only and show their light capture in both themes
  (`src/components/screenshotThemes.ts`, tested with `npm test`).

  Use `pending` for a planned screenshot until its capture is registered. An unknown name without `pending` fails the build.

## Screenshots

All screenshots come from the real application with real public projects (listed on the page *About → Example projects*). They
are made by the screenshot generator in `tools/showcase` (see `tools/showcase/README.md`, scenario `docs`):

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

It writes the images to `screenshots/img/docs` and their sizes and marks to `src/data/screenshots.json`, in light and dark and in the
nine languages (the dark theme is the Dark Mode plugin's, taken with its documentation stand-in). `--langs de,fr` limits a run to some
languages and `--themes dark` to one theme (the others are kept); `--docs-steps setup` or `--docs-steps models`
renews one part; `--compose-only` renders the images again from the last captures (template work, no app).

**The images are in a repository of their own**, not in main and not in the site. They change with every UI change and exist in nine
languages and two themes (about 9,000 files, 1 GB), more than a GitHub Pages site may hold. The public repository
`context-index/contextindex-docs-screenshots` contains only the images (`img/docs/<name>.<lang>.<theme>.webp`) with a README and the
licence, and has **one tag per release** (`docs-0.9.0-beta.7`). Every page links its images there and the browser loads them into the page.
Main keeps `src/data/screenshots.json` (sizes and marks, so the page reserves the room before an image arrives) and the registry.

`docs-images.config.json` is the only place that says where the images are:

| Key | Meaning |
|---|---|
| `repository` | The images repository, `<owner>/<name>`. |
| `base` | The address of its files, https with a slash at the end. Placeholders: `{repository}`, `{owner}`, `{name}`, `{tag}`. For jsDelivr `https://cdn.jsdelivr.net/gh/{repository}@{tag}/` (check its size limits first); for GitHub Pages of the images repository `https://{owner}.github.io/{name}/`, which serves a single state for every version. |
| `tags` | The tag each version of the documentation shows: `current` (Next) and every cut version. |

`src/components/imageUrl.ts` builds every address from it. The checks need no build:

```bash
npm test                                              # among others the address of every screenshot, language and theme
npm run check-images                                  # pages, registry, metadata and configuration agree
npm run check-images -- --images <folder>             # and the folder has every image with the registered content
npm run check-images -- --remote                      # and the tags of the images repository have every image
npm run check-built-images                            # after a build: five pages in Chrome
npm run check-built-images -- --allow-missing          # and a case with no current capture is a warning, not a failure (CI)
```

`check-images` fails for a page that names a screenshot without an image; `--allow-missing` makes that a warning (CI, because new captures
are made in a later pass and the page shows its notice until then). `check-built-images --allow-missing` is the same idea for the built
pages: a language/theme with no current capture anywhere, or a fallback notice on the page it does open, is a warning, not a failure; a
real defect in a page that does show a current capture (wrong theme or direction, a broken image address, no natural width) still fails.

**Publishing images** is a step of the release, after the generator run and the registry are final. Both scripts write nothing to GitHub:

```bash
node scripts/docs-images/scan-images.mjs --images <folder> --terms <file>     # nothing private in names, metadata or (--ocr) pictures
node scripts/docs-images/release-images.mjs --images <folder> --repo <clone of the images repository> --tag docs-0.9.0-beta.7
```

The second one puts exactly the images the pages show into one commit with the tag and prints the `git push` commands. Push the images
first, then merge the change of `docs-images.config.json`. Never move a published tag: the pages of a version rely on it.

**For the generator**, the images repository has the branch `work`: the working set, which every capture run starts from and which is ahead
of the last published tag. `docs-site/screenshots/` (ignored by Git) is a shallow clone of it:

```bash
npm run fetch-screenshots                  # clones the branch work (about 1 GB), or fast-forwards the clone
```

The generator writes its images there; commit them there, one commit per language, and `git push origin work` from there. Options:
`--branch` (also a tag of the images repository), `--repo <url>`, `--depth <n>`. While the folder exists, `npm run start` shows its images
in Next instead of the published ones, so new captures can be checked first. No image ever enters this repository, on no branch: a plain
`git clone` would download them all.

**Images of a run on GitHub Actions** (`tools/media/README.md`, "Screenshots on GitHub Actions") are an artifact of the run, kept for 7 days.
From the top of this repository, with `gh` signed in:

```bash
node scripts/docs-images/publish-run-images.mjs --run <run id> --repo docs-site/screenshots
```

It downloads the artifact, checks every image against its manifest, makes one commit per language on `work` and prints the `git push`
command; it never pushes. `--images <folder>` takes an artifact that is already downloaded. Scan new images for private data
(`scan-images.mjs`, above) before you push: the repository is public.

**Creating the branch `work`** (once; the maintainer runs it). It starts at `main` of the images repository, so it has the license and the
README, and takes the images of the branch `docs-screenshots` of this repository:

```bash
git clone --single-branch --branch main https://github.com/context-index/contextindex-docs-screenshots.git docs-images
cd docs-images
git switch -c work
git fetch --no-tags --depth 1 https://github.com/context-index/ContextIndex.git docs-screenshots
git rm -r --quiet img
git checkout FETCH_HEAD -- img
git commit -m "Working set of the screenshot generator"
git push origin work
```

The images must be those of the registry on main (`npm run check-images -- --images <clone>`). To start from another set, name its branch in
the `git fetch` line.

The GitHub Pages workflow builds every locale on docs changes to main, on pull requests that change the docs (without publishing) and on
manual dispatch, and then opens five built pages in a browser to check their images.
To publish, select **Settings → Pages → Build and deployment → Source → GitHub Actions** and run **Docs site** on main.
The workflow checks the publishing source before uploading or deploying. The public site is `https://docs.contextindex.ch/`,
the custom domain of the repository's Pages (DNS: CNAME `docs` to `context-index.github.io`); the former addresses under
`https://context-index.github.io/ContextIndex/` redirect there.

Three image types, all on the same calm backdrop (the theme's flat page colour with a faint regular grid; one hairline and one soft
shadow around the window or the component, 40 px on every side; WebP in full colour):

| Type | Used for | Look |
|---|---|---|
| Page view | Where something is on a page (the setup page, Local AI models, Model events) | The page at 1200 × 900 CSS pixels in a browser window with a title bar and the address. Cut at a natural boundary, or faded out where the page goes on. 1100 CSS pixels wide. |
| Detail view | One component (a model card, the connection checks, a setup step) | The component on its own, at the app's size. A part of a larger card gets a panel in that card's colour. A tall component is cut around its marked parts and faded out. |
| Annotated | Either of them with numbered callouts | Up to five marks: a ring held off the text and controls (10 pixels, less only where a neighbour is closer) and a light veil over the rest. Six marks and more (forms, the model card): number badges only. Badges sit in the start margin (right in Arabic), level with the first line or control of the marked part, in one column where the layout allows; a control further in gets its badge right before it (right after it when there is no room). Badges never cover text or controls. |

## Versions

The documentation exists once per minor release, with Docusaurus' own versioning, and as "Next" for main:

| Address | Shows |
|---|---|
| `/docs/…` | the latest release (the first name in `versions.json`) |
| `/docs/0.9/…` | an older release |
| `/docs/next/…` | the pages of main ("Next", Docusaurus' `current`) |

The version menu below the top bar (`src/theme/Navbar`, `VersionMenu`) switches between them and appears once a version is cut. The section
tabs and the screenshots stay in the version that is open (`src/theme/NavbarItem`, `src/components/Screenshot.tsx`). Before the first
version is cut, the site is unversioned: there is no `versions.json` and `/docs` is main, exactly as before.

A version is named after the minor of its releases: `0.9.0-beta.7`, `0.9.0` and `0.9.3` are all `0.9`, so a patch release updates the
version of its minor and the next minor starts a new one. Its files (`scripts/docs-versions.cjs` knows the layout):

| Path | Content |
|---|---|
| `versions.json` | The cut versions, newest first. |
| `versioned_docs/version-<name>/` | The English pages as they were when the version was cut. |
| `versioned_sidebars/version-<name>-sidebars.json` | `sidebars.ts`, evaluated. |
| `i18n/<code>/docusaurus-plugin-content-docs/version-<name>/` and `version-<name>.json` | The translated pages and the sidebar labels. |
| `versioned_screenshots/version-<name>.json` | The screenshots the pages showed: name, language and theme, the file and its SHA-256, its size and numbered marks. |
| `docs-images.config.json`, `tags.<name>` | The tag of the images repository that holds them. |

The generated release notes page (`docs/release-notes.md`) is not part of a snapshot: the build writes it into every version
(`scripts/release-notes.cjs`), so each version lists every release.

### Cutting a version at a release

One step per release, in the pull request that adds the release's notes to `CHANGELOG.md` (docs/RELEASING.md moved to the developer guide:
*Contributing and releases → Cutting the documentation version*). On the commit that is being released (for a patch release of an older
minor: on its `release/X.Y` branch, not on main; the step copies the pages as they are in the checkout):

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.7       # creates the version 0.9, or updates it
npm run docs-version -- check                  # every file of every version is there, no folder is unlisted
```

Commit what it wrote (`versions.json`, `versioned_*`, the version folders of `i18n/`, `docs-images.config.json`). The version shows the
images of the tag main shows at the cut; `--images-tag <tag>` names another one. The tag must be in the images repository before the
site is built (see [Screenshots](#screenshots)).

Rehearse on a copy: `cp -r docs-site /tmp/site-copy` (without `node_modules` and `build`; the registry
`../tools/media/screenshots/screenshots.registry.json` must exist next to the copy), then
`node scripts/docs-version.mjs cut 0.9.0 --site /tmp/site-copy/docs-site --allow-missing-screenshots`. `--dry-run` only reports.
`tests/docs-versions.test.mjs` does this on a small throwaway site (`npm test`).

A version is not rebuilt from its own source: the components of `src/` are shared by all versions. Keep their properties backward
compatible (an old page must keep rendering), and correct a version's pages only for an error in a published release.

### The size of the site

GitHub Pages accepts 1 GB. The screenshots are not part of the site (a build that contains one fails), so a version costs only its pages,
scripts and search index in nine languages: about 650 MB for Next and one version.

The search indexes (one per language and version, 14 to 22 MB of JSON each) are stored compressed: after the build,
`scripts/compress-search-index.mjs` replaces every `search-index.json` with `search-index.json.gz`, about a quarter of the size, and the
search decompresses it in the browser (`src/components/searchIndex.ts`). The search plugin has no option for this, so
`scripts/search-index-loader.cjs` changes the one line of its worker that reads the index; the build fails when a plugin update changes
that line. `docusaurus build` without the npm script leaves the plain files, which the search reads as well.

`npm run build` fails when the build is larger than `DOCS_MAX_SITE_MB` (default 950) and always prints where the bytes are
(`scripts/check-site-size.mjs`). Every version also adds the HTML of nine languages (the pages, the search index): when the budget runs
out, build fewer versions with `DOCS_ONLY_VERSIONS=current,0.10` (comma-separated, `current` is Next; the latest release is always built).

### The application's Help links

The Help icon opens the page in the version of the running build: `docs/0.9/…` for any 0.9 release, `docs/next/…` for a development build
(`DocumentationOptions.ResolveVersion`, `DocumentationLinks`). `ContextIndex:Documentation:Version` overrides it (`latest` links the unprefixed
address, for a mirror that holds one version only). The release step above therefore belongs to the first release of a minor: until the
version exists, its Help links lead nowhere.

## Translating

English is the source. A translation is a copy of the English file at the same path under `i18n/<locale>/`:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

A page that has no translation yet is shown in English in that language, so a language can be completed page by page.

Conventions:

- **German**: informal "du", Swiss spelling (no "ß": "ss"). **Arabic**: Modern Standard Arabic. The other languages follow the tone
  of the product's own translation.
- **UI labels** are written exactly as the product shows them **in that language**: take them from
  `src/ContextIndex.Web/Resources/SharedResource.<lang>.resx`, so the documentation matches the screen.
- Keep code, commands, identifiers, configuration keys, file names, URLs, front matter keys, component props (`name`, `region`),
  heading anchors used by links, admonition types and the Markdown structure unchanged. Translate `title`, `description`, `alt`,
  `caption`, the admonition titles and the text.
- After changing the texts of components, the navbar or the footer, refresh the JSON files: `npm run write-translations -- --locale de`
  (it keeps existing translations and adds new keys with the English text).
- Review every translation: structure intact, links and anchors still work (`npm run build` checks them), nothing added or left out.

## Upgrading Docusaurus

Versions are pinned exactly (`.npmrc` has `save-exact=true`) and committed with `package-lock.json`. Upgrade deliberately: choose
versions that are at least two weeks old, update `package.json`, run `npm install`, `npm run build` and check the pages in light, dark
and Arabic.
