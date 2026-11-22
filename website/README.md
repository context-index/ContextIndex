# ContextIndex documentation site

The user, administrator and developer documentation of ContextIndex, built with [Docusaurus](https://docusaurus.io/) 3 (TypeScript),
in the nine languages of the product. English is the source; the other languages are translations of it.

The repository's `README.md` stays separate (pitch, screenshots, quick install). The Markdown files in `docs/` at the repository root are
developer notes that will move into this site's developer guide over time.

## Requirements

- Node.js 20 or later (Node 24 is used for development). The site is the only part of the repository that needs Node.
- No network access at runtime: the site loads no fonts, scripts or search services from third parties. Fonts are the product's own
  files (`src/ContextIndex.Web/wwwroot/fonts`, bundled at build time), search is a local index built with the site
  ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)).

## Preview

```bash
cd website
npm ci
npm run start                    # English, http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar     # one other language (de, fr, es, it, pt, tr, el, ar); Arabic is right-to-left
```

The development server shows one language at a time. To preview the finished site with **all languages** and the language switcher:

```bash
npm run build                    # all nine languages into website/build; fails on broken links
npm run serve                    # http://127.0.0.1:3000/ (German at /de/, Arabic at /ar/, ...)
```

`npm run build -- --locale en` builds a single language, which is faster while writing.

## Structure

| Path | Content |
|---|---|
| `docs/` | The English pages, one folder per section: `getting-started`, `installation`, `user-guide`, `administration`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about`. |
| `sidebars.ts` | The information architecture: every section and page in reading order. Add new pages here. |
| `i18n/<locale>/` | Translations: `docusaurus-plugin-content-docs/current/` (pages), `code.json` (texts of the React components), `docusaurus-theme-classic/navbar.json` and `footer.json`, `docusaurus-plugin-content-docs/current.json` (sidebar labels). |
| `src/css/custom.css` | The theme: the product's colour tokens (light and dark), fonts, navigation, tables, admonitions. |
| `src/components/` | `Screenshot` (theme- and language-aware screenshots with numbered callouts), `MadeInSwitzerland` (header and footer line with the inline SVG heart and Swiss flag). |
| `src/theme/` | Two small theme extensions: the navbar item type `custom-madeInSwitzerland` and the footer bottom line. |
| `src/pages/` | The home page and the license placeholder page. |
| `src/data/screenshots.json` | Written by the screenshot generator: size and callout regions of every screenshot. Do not edit by hand. |
| `static/img/docs/` | Written by the screenshot generator: `<name>.<lang>.<theme>.png`. |
| `static/img/brand/` | Copies of the logos from `docs/brand`. |

The **License** link of the header and footer is a placeholder: `LICENSE_URL` at the top of `docusaurus.config.ts` is `null`, so
the link opens `/license` ("License pending"). Set `LICENSE_URL` to the published license text when it is final.

## Writing pages

The documentation is written like the manual of a device: every control of a screen, every setting and every message, with its
cause and its solution, readable by users and by new developers.

- **Front matter**: `title` and `description` (one sentence; it is the search snippet). Use `.mdx` when the page uses components.
- **A page per screen** in the user guide, in the order of the product's navigation. Start with what the screen is for and where to
  find it, then a screenshot with numbered callouts and a numbered list that explains each number, then details, messages and
  solutions, use cases and related pages.
- **Quote the product exactly.** Take labels from `src/ContextIndex.Web/Resources/SharedResource.resx` and messages from the code
  (`ServiceMessages.cs`, the resx). Mark UI labels with `<span class="ci-ui">…</span>` and quoted messages with
  `<span class="ci-msg">…</span>`.
- **Admonitions**: `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger` with a title in brackets, for example
  `:::warning[Choose now]`.
- **Unwritten pages** keep the info box "This page is being written" and the list of what they will cover.
- **Links** between pages are relative Markdown links (`../troubleshooting/pgvector-not-available`). The build fails on broken links
  and anchors.
- **Screenshots**:

  ```mdx
  import Screenshot from '@site/src/components/Screenshot';

  <Screenshot
    name="ai-models/card-idle"
    alt="A model card with its measurements"
    marks={[{n: 1, region: 'chip'}, {n: 2, region: 'device-select'}]}
  />
  ```

  `name` is a screenshot of the generator, `region` a region it recorded (see `src/data/screenshots.json`). The component shows the
  light or dark variant with the site's colour mode, the Arabic capture on Arabic pages and the English capture in every other
  language. Callouts are a thin outline around the region and a numbered badge in the frame's margin beside the image, level
  with the region: nothing is drawn across the screenshot's text.

## Screenshots

All screenshots come from the real application with real open-source projects (listed on the page *About → Example projects*). They
are made by the screenshot generator in `tools/showcase` (see `tools/showcase/README.md`, scenario `docs`):

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

It writes `static/img/docs` and `src/data/screenshots.json` in light and dark, English and Arabic. `--docs-steps setup` or
`--docs-steps models` renews one part.

## Translating

English is the source. A translation is a copy of the English file at the same path under `i18n/<locale>/`:

```text
website/docs/getting-started/first-run-setup.mdx
website/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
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
