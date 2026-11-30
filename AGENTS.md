# Instructions for AI agents

## Product intro review (owner decision 2026-11-29)

Save the editable Remotion scenes, measured timing, script and input references for each intro. For a revision, reuse existing pictures and unchanged voice takes. Show the owner the actual composition with narration in a browser before rendering that revision. Give the working Studio link, source path and Windows restart command. Play back any reported audio boundary and check the corresponding samples in the mixed WAV.

Frame ContextIndex product intros around how a coding assistant reaches indexed sources through MCP. Spell out Model Context Protocol on first use. Give it a dedicated early product interaction and show a real read-only tool call, its returned citation and the passage it opens. Local AI chat, search and graph scenes can then build on the same example. Use the website hero’s legible vector formulas beside indexing and the previously approved narrated tour as the reference for product-window motion. Order the tour by what the viewer uses ContextIndex for. Demonstrate MCP before explaining setup. Explain how embedding models retrieve evidence, which source material each example suits, and how to install an external ONNX model. Show the GGUF download and memory choice separately when introducing local chat. Keep the entire model card and its actions inside the browser throughout loading, ready and generation. Check the moving card in Studio. Document which source files the owner can edit and how Studio refreshes. Record production measurements and dated costs with the storyboard. See the [product intro review skill](tools/media/skills/contextindex-video-preview/SKILL.md).

## Translate every ticket immediately (owner decision 2026-11-27)

Every new or changed text is translated **in the same ticket**, into all eight other languages (ar, de, el, es, fr, it, pt, tr):

- **UI strings, API and CLI reference texts and documentation pages:** add the key to `SharedResource.resx` / `ApiDocs.resx` **and** to
  every `SharedResource.<code>.resx` / `ApiDocs.<code>.resx`, the CLI texts to every `CliReference/Translations/<code>.json`, and every
  new or changed docs page to `docs-site/i18n/<code>/...`. Then regenerate the API and CLI reference pages in every language with their
  generators (`CONTEXTINDEX_API_REFERENCE_OUT`, `CONTEXTINDEX_UPDATE_CLI_DOCS=1`).
- **Changing an English text:** re-translate its translations in the same change, so nothing is left stale.
- **How:** read `media translations context <key>` first and keep the glossary (`tools/media/catalog/glossary.jsonl`); placeholders,
  plural forms and `ci-ui` quotes must match. Arabic: fluent Modern Standard Arabic, no literal possessives, "code" = "الكود البرمجي",
  "Edition" = "الإصدار" (with a version next to it: version = "رقم الإصدار"). German: informal "du".
- **Check:** `media sync`, `media translations status` and the translation and style tests with **`CONTEXTINDEX_STRICT_TRANSLATIONS=1`**:
  the ticket's keys and pages are neither pending nor stale. Never copy the English text into a translation file.
- The pending-translation mechanism (`tests/Shared/PendingTranslations.cs`, `PendingTranslations.SkipIfUiTextPending`) stays as a safety
  net for older keys; it is not a reason to leave a new key untranslated.
- **Screenshot and video generation stays deferred** to the pre-public pass: do not run `media regenerate` or `media video render`; run
  `media sync`, which leaves the affected variants `outdated`. **Capture definitions are not deferred:** every new or changed page,
  section, card, setting or dialog gets its capture call in `tools/showcase/Docs`, its catalog entry and `data-ui-id` in the same ticket
  (then `media scan`), so the missing screenshot is registered.
- **Tests per ticket:** run the tests of the feature (its test classes, the translation tests for its keys, the parity tests when it adds
  operations). The full suites run after several features are merged.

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
6. **Regeneration is deferred to the pre-public pass** (see *Translate every ticket immediately*): per ticket, leave the affected variants
   `outdated` in the registry and say so. When the owner asks for it (or in the pre-public pass), regenerate only the affected assets:
   `media regenerate --affected --base main --work <dir> --cache <dir>` (or `--outdated`; add `--lang` / `--theme` when only some
   variants are affected), and `media video render <id> --lang <l>` for the videos `media video status` reports. **Never** regenerate
   everything (`--force-all`) unless the owner asks for it explicitly.
7. **Validate:** `media validate` (and `media validate --published` when the screenshot branch is fetched); after a regeneration look at
   a sample of the regenerated images, at least one right-to-left (Arabic) variant.
8. **Update registries and indexes:** `media scan` after changing capture code or adding a screenshot; `media index` after editing
   the video registry. Commit the registries, indexes and `docs-site/src/data/screenshots.json` with your change; images go to the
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

- **Per ticket: translate immediately** (see *Translate every ticket immediately*). A new key gets all eight translations, and a changed
  English text gets its translations updated, in the same change.
- **When translating:** read `media translations context <key>` first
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
