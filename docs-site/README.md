<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# ContextIndex documentation site

The user, administrator and developer documentation of ContextIndex, built with [Docusaurus](https://docusaurus.io/) 3 (TypeScript),
in the nine languages of the product. English is the source; the other languages are translations of it.

The repository's `README.md` stays separate (pitch, screenshots, quick install). The developer notes that used to be in `docs/` at the
repository root now live in this site; the files left in `docs/` are one-line pointers kept because code, scripts or product texts name
them.

## Requirements

- Node.js 20 or later (Node 24 is used for development). The site is the only part of the repository that needs Node.
- No network access at runtime: the site loads no fonts, scripts or search services from third parties. The one exception is the intro
  video on the home page, which loads from YouTube (`youtube-nocookie.com`) only after a click. Fonts are the product's own
  files (`src/ContextIndex.Web/wwwroot/fonts`, bundled at build time), search is a local index built with the site
  ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)).

## Preview

```bash
cd docs-site
npm ci
npm run fetch-screenshots        # the screenshots (branch docs-screenshots) into docs-site/screenshots; again after they change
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
| `src/components/` | `Screenshot` (theme- and language-aware screenshots; checks their numbered callouts against the page), `MadeInSwitzerland` (the website's footer line with the inline SVG heart and Swiss flag), `siteLinks.ts` (the addresses of the website and the performance site, the languages and flags of the language menu), `themeChoice.ts` (the theme choice shared with the other sites, see below). |
| `src/clientModules/` | `themeSync.ts`: keeps the theme menu's choice and adds it to the links to the other contextindex.ch sites. |
| `src/theme/` | Two replaced theme components. `Navbar`: the website's top bar (logo, Home, How it works, Performance, Docs, the language menu, the theme menu), the documentation's sections as a row of section tabs below it (from `themeConfig.navbar.items`) with the search, and the menu on narrow screens. `Footer`: the website's footer. |
| `src/pages/` | The home page, and `/docs`, which leads to the getting-started page (the build also writes `docs/index.html` for `/docs/`). |
| `src/data/screenshots.json` | Written by the screenshot generator: size, type and numbered marks of every screenshot. Do not edit by hand. |
| `screenshots/` | Not in main (ignored by Git): the screenshots, fetched from the branch `docs-screenshots` (`img/docs/<name>.<lang>.<theme>.webp`). See "Screenshots". |
| `scripts/` | `fetch-screenshots.mjs` (the screenshots into `screenshots/`), `check-screenshots.mjs` (reports the number of publishable variants before each build), `docs-version.mjs` (the release step of the versions), `docs-versions.cjs` (their layout), `fetch-version-screenshots.mjs`, `compress-search-index.mjs` with `search-index-loader.cjs`, `check-site-size.mjs` (see [Versions](#versions)). |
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
  for the reader of the source. The page displays a capture when the registry marks that language and theme valid, the
  image matches its registered SHA-256, and its numbered regions match the page. Otherwise readers see a translated
  availability notice and the original caption. Every screenshot has a light and a dark capture: the dark site theme shows the dark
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

**The images are not in main.** They change with every UI change and exist in nine languages and two themes (about 2,000 files), so
they live on the orphan branch `docs-screenshots` (only `img/docs/<name>.<lang>.<theme>.webp` and a README), and main keeps only
`src/data/screenshots.json`. `docs-site/screenshots/` (ignored by Git) holds them locally:

```bash
npm run fetch-screenshots                  # a copy of img/docs of the branch: for building and previewing
npm run fetch-screenshots -- --worktree    # a Git worktree of the branch: for the generator, commit the images there
npm run check-screenshots                  # report available and pending variants
```

`fetch-screenshots` fetches the branch from `origin` and copies the remote's branch, or the local branch when it is ahead (images
committed here and not pushed yet). Options: `--remote`, `--branch`, `--depth 1` (shallow, used by CI), `--ref <ref>` (no fetch).
After a generator run: commit the images in `docs-site/screenshots` (one commit per language is fine) and `src/data/screenshots.json` in
main; **push `docs-screenshots` first**, then main, so main never lists images the branch does not have.

The production build copies verified images to `build/img/docs`, shared by all languages and versions, each named by its content (see [Versions](#versions)).
The GitHub Pages workflow builds every locale on docs changes to main and on manual dispatch.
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
| `versioned_screenshots/version-<name>.json` | The screenshots the pages showed: name, language and theme, the SHA-256 of the image, its size and numbered marks, the commit of `docs-screenshots` and the tag `docs-screenshots-<name>`. |

The generated release notes page (`docs/release-notes.md`) is not part of a snapshot: the build writes it into every version
(`scripts/release-notes.cjs`), so each version lists every release.

### Cutting a version at a release

One step per release, in the pull request that adds the release's notes to `CHANGELOG.md` (docs/RELEASING.md moved to the developer guide:
*Contributing and releases → Cutting the documentation version*). On the commit that is being released (for a patch release of an older
minor: on its `release/X.Y` branch, not on main; the step copies the pages as they are in the checkout):

```bash
cd docs-site
npm ci
npm run fetch-screenshots                      # the images of the current captures; the step reads their hashes
npm run docs-version -- cut 0.9.0-beta.7       # creates the version 0.9, or updates it
npm run docs-version -- check                  # every file of every version is there, no folder is unlisted
```

Commit what it wrote (`versions.json`, `versioned_*`, the version folders of `i18n/`). It also prints the commands that keep the images
reachable; the owner runs them once per cut, before the site is built, because main's images change after the cut:

```bash
git tag -f docs-screenshots-0.9 <commit of docs-screenshots>
git push -f origin docs-screenshots-0.9
```

Rehearse on a copy: `cp -r docs-site /tmp/site-copy` (without `node_modules`, `build` and `screenshots`; the registry
`../tools/media/screenshots/screenshots.registry.json` must exist next to the copy), then
`node scripts/docs-version.mjs cut 0.9.0 --site /tmp/site-copy/docs-site --allow-missing-screenshots`. `--dry-run` only reports.
`tests/docs-versions.test.mjs` does this on a small throwaway site (`npm test`).

A version is not rebuilt from its own source: the components of `src/` are shared by all versions. Keep their properties backward
compatible (an old page must keep rendering), and correct a version's pages only for an error in a published release.

### Screenshots and the size of the site

The images are the bulk of the site (about 700 MB for one version), and GitHub Pages accepts 1 GB. Two measures keep versions cheap:

- **One file per content.** The build publishes every image once, as `img/docs/<first 16 hex digits of its SHA-256>.webp`, whichever
  language, theme or version shows it (`scripts/current-screenshots.cjs`, `servedPath`). A version adds only the images that differ from
  every other version. The development server still serves `screenshots/` under the images' own names.
- **Old images stay on the branch.** A version's manifest records the content hash of each image. The images of main change after the
  cut, so `npm run fetch-version-screenshots` (CI: `--strict`) takes those that no longer exist among the current ones from the tag
  `docs-screenshots-<version>` into `screenshots/versions/<hash>.webp`; every image is checked against its hash. Nothing is copied into
  `versioned_*`, and no image of a version is stored twice. A page whose image is missing shows the usual "being prepared" notice.

The search indexes (one per language and version, 14 to 22 MB of JSON each) are stored compressed: after the build,
`scripts/compress-search-index.mjs` replaces every `search-index.json` with `search-index.json.gz`, about a quarter of the size, and the
search decompresses it in the browser (`src/components/searchIndex.ts`). The search plugin has no option for this, so
`scripts/search-index-loader.cjs` changes the one line of its worker that reads the index; the build fails when a plugin update changes
that line. `docusaurus build` without the npm script leaves the plain files, which the search reads as well.

`npm run build` fails when the build is larger than `DOCS_MAX_SITE_MB` (default 950) and always prints where the bytes are
(`scripts/check-site-size.mjs`). Every version also adds the HTML of nine languages (the pages, the search index): when the budget runs
out, build fewer versions with `DOCS_ONLY_VERSIONS=current,0.10` (comma-separated, `current` is Next; the latest release is always built),
or shrink the images. Hosting images outside the artefact, for example as release assets, would need a second origin and was not chosen.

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
