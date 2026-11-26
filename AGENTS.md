# Instructions for AI agents

## English only per ticket (owner decision 2026-11-26)

Features keep changing until ContextIndex goes public, so translations and media are made **once**, in the pre-public preparation
phase, not per ticket:

- **Write new UI strings, API and CLI reference texts and documentation pages in English only.** Add the key to the neutral
  `SharedResource.resx` (or `ApiDocs.resx`, the English page to `website/docs`) and nothing to the other eight languages: no
  `SharedResource.<code>.resx` entry, no page under `website/i18n`, no entry in `CliReference/Translations/<code>.json`. Never copy the
  English text into a translation file to silence a report: it hides the pending state, and the style tests reject English prose there.
- **A key or page that only English has is *pending*, not an error.** The UI shows the English text (resource fallback to the neutral
  resources, in every culture including region cultures such as `pt-PT`), the API reference falls back per text, the documentation site
  shows the English page, and the generated API and CLI reference pages show the English text: regenerate them in every language with
  their generator as before (`CONTEXTINDEX_API_REFERENCE_OUT`, `CONTEXTINDEX_UPDATE_CLI_DOCS=1`; that is mechanical, not translating).
- **Tests report pending translations instead of failing** (`tests/Shared/PendingTranslations.cs`: the count and the first keys in the
  test output and as a test warning). A translation that exists must still pass every quality check (placeholders, plural forms, style,
  stale texts, leftovers: a key that English no longer has must be removed from every language). A test that checks a text in every
  language skips the languages where it is pending: `PendingTranslations.SkipIfUiTextPending(code, "Key1", "Key2")` (or
  `PendingKeys(...)` + `Report(...)` for a list of keys), so a new feature's tests may assert English only.
- **Changing an English text** makes its existing translations *stale* (`media sync` marks them): leave them stale (do not re-translate,
  do not confirm) and report them.
- **Do not regenerate documentation screenshots or videos per ticket.** Run `media sync` as below; it leaves the affected variants and
  videos `outdated` and the tutorials flagged. Do not run `media regenerate` or `media video render`; report the affected assets.
- **The pre-public pass** (when the owner starts it) translates every pending and stale key (`media translations status`,
  `media translations export --pending --stale --lang <code> --out <file>`, `media translations import <file>`), the pending
  documentation pages and CLI texts, regenerates the reference pages and every outdated screenshot and video, and ends with every test,
  `media sync` and `media translations status` run with **`CONTEXTINDEX_STRICT_TRANSLATIONS=1`**: then a pending or stale translation
  fails again exactly as before (`tools/media/README.md`, "English only per ticket").

## Screenshots and videos (mandatory when you change the UI)

**Run `media sync` before committing any change to the product** (`dotnet run --project tools/media/ContextIndex.Media -- sync`, or
`--base main` for a whole branch) and commit what it writes (`tools/media/**`) with the change. It marks the affected screenshots,
videos and tutorials, updates the feature catalog (SQLite, JSON Lines, CATALOG.md) and lists the gaps you must close: a `data-ui-id`
without a catalog entry (an error: `media validate` fails), changed components without a catalog entry or without a `data-ui-id`. It
also lists pending translations (keys only English has) and stale translations: no error until the pre-public pass (above). The opt-in
hook `git config core.hooksPath tools/media/hooks` runs it for you.

The documentation screenshots and the product videos are generated from the real application and tracked in registries
(`tools/media/README.md`). Whenever you modify the UI (components, style sheets, design tokens, scripts, fonts, icons, UI strings in any
language) or the screenshot generator (`tools/showcase`) or a video (`tools/media/remotion`):

1. **Inspect the registries first:** `tools/media/screenshots/SCREENSHOT_INDEX.md`, `tools/media/videos/VIDEO_INDEX.md`, or
   `media find-by-source <file>` for the files you are about to change. The registries and their dependency data are the authoritative
   starting point; do not guess which screenshots show a component.
2. **Identify the affected assets** before you start, and again when you are done: `media affected` (your working tree against
   `HEAD`, or `--base main` for a whole branch). It is a dry run.
3. **Modify the source.**
4. **Run the relevant UI tests** (`tests/ContextIndex.Web.Tests`, the end-to-end tests of the pages you touched).
5. **Run the dependency-aware change detection** again: `media affected --base main` and `media status`. A file reported as
   unmappable makes everything affected: check whether it really changes pages; if not, say so and use `--assume-neutral`.
6. **Regeneration is deferred to the pre-public pass** (see *English only per ticket*): per ticket, leave the affected variants
   `outdated` in the registry and say so. When the owner asks for it (or in the pre-public pass), regenerate only the affected assets:
   `media regenerate --affected --base main --work <dir> --cache <dir>` (or `--outdated`; add `--lang` / `--theme` when only some
   variants are affected), and `media video render <id> --lang <l>` for the videos `media video status` reports. **Never** regenerate
   everything (`--force-all`) unless the owner asks for it explicitly.
7. **Validate:** `media validate` (and `media validate --published` when the screenshot branch is fetched); after a regeneration look at
   a sample of the regenerated images, at least one right-to-left (Arabic) variant.
8. **Update registries and indexes:** `media scan` after changing capture code or adding a screenshot; `media index` after editing
   the video registry. Commit the registries, indexes and `website/src/data/screenshots.json` with your change; images go to the
   `docs-screenshots` branch, video inputs to `media-assets`, renders to the `media-renders` release (the owner pushes).
9. **Keep the feature catalog current:** a new or changed page, section, element, setting or action gets its entry in
   `tools/media/catalog/features.jsonl` (`media catalog import-features`), then `media catalog link --auto` and `media catalog check`.
   Tutorials flagged `needs-regeneration` are re-recorded (or their flag is cleared with `media catalog confirm <asset>` after checking
   that the change does not show); never clear a flag without that check. `media catalog validate` must pass.
10. **Report** the affected (left `outdated` per ticket), regenerated, preserved (no visual change), unchanged/skipped and failed
   assets, the catalog flags raised and cleared, and the pending and stale translations raised, cleared and still open, with the numbers
   from the tool's output.

**Stable UI ids:** a page, section, element, setting, dialog or action of the feature catalog carries `data-ui-id="<catalog id>"` (not
the HTML `id`; repeated items add `data-ui-key="<item key>"`). Page ids come from the route (`/admin/ai-models` → `admin.ai-models`, `/` →
`home`), everything else nests below with dots (`admin.ai-models.loaded-card.eject`); the ids are the catalog's `features.jsonl` ids.
Never rename or remove an existing `data-ui-id` without changing the catalog in the same change. Capture code selects by
`[data-ui-id='…']`.

**Translations (every UI string has a stable id: its resx key):** the translation catalog (`tools/media/catalog/translations.jsonl`,
`TRANSLATIONS.md`, tables in the SQLite) records the English text every translation was made for. When you change an English text,
`media sync` marks every translation that did not change with it **stale** (`en_was` keeps the text it was made for).

- **Per ticket: English only** (see *English only per ticket*). A new key is pending in the other languages; a changed English text
  leaves its translations stale. Both wait for the pre-public pass; report them.
- **When translating (the pre-public pass, or when the owner asks for a translation):** read `media translations context <key>` first
  (where the string appears: components, `data-ui-id`, features, screenshots, docs pages; placeholders and plural arguments; the
  translator note; the glossary terms with their approved translations) and keep the glossary's wording
  (`tools/media/catalog/glossary.jsonl`, `media translations glossary`). `media translations export --pending --stale --lang <code> --out
  <file>` / `media translations import <file>` hand the pending and stale keys to a translator with their context.
- **Stale translations:** `media translations stale [--lang <code>]` lists them with the old and new English text. Re-translate them
  (the next `media sync` clears the mark), or, only after checking in that language that the translation still fits the new text (a
  typo or punctuation fix in English), `media translations confirm <key> --lang <code>` (a `Prefix*` pattern confirms several keys).
  Never confirm without that check.
- **Translator notes:** `media translations note <key> "<text>"` when a string is ambiguous (a verb or a noun, a button or a heading, a
  term that must stay English).
- **Docs quote UI strings by key:** `<span class="ci-ui" data-key="<resx key>">…</span>` (`ci-msg` for messages; `data-quote="partial"`
  for a part of the text). The quoted text must be the resource text in the page's language (placeholders `{0}` and plural counts match
  any text); `media validate` fails when it is not, so after changing a quoted string fix the quotes the error lists.
  `media translations docs` checks the quotes, `media translations docs annotate --write` keys every quote whose text is exactly one
  resource text.

**Catalog storage:** `tools/media/catalog/media-catalog.sqlite` is committed and rebuilt by the tool; never edit it by hand without
`media catalog export`. On a merge conflict in it, resolve the JSON Lines and run `media catalog build`.

`media <command>` is `dotnet run --project tools/media/ContextIndex.Media -- <command>` (also `pwsh tools/media/media.ps1` and
`bash tools/media/media.sh`). New screenshots need a capture call in `tools/showcase/Docs` (see `tools/showcase/README.md`), then
`media scan` and `media regenerate --missing`. Prefer `data-testid` selectors in capture code; they map a screenshot to its component.
