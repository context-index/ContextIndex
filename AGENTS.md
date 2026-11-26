# Instructions for AI agents

## Screenshots and videos (mandatory when you change the UI)

**Run `media sync` before committing any change to the product** (`dotnet run --project tools/media/ContextIndex.Media -- sync`, or
`--base main` for a whole branch) and commit what it writes (`tools/media/**`) with the change. It marks the affected screenshots,
videos and tutorials, updates the feature catalog (SQLite, JSON Lines, CATALOG.md) and lists the gaps you must close: a `data-ui-id`
without a catalog entry (an error: `media validate` fails), changed components without a catalog entry or without a `data-ui-id`,
missing translations of new strings (every UI language needs every key) and stale translations (below). The opt-in hook
`git config core.hooksPath tools/media/hooks` runs it for you.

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
6. **Regenerate only the affected assets:** `media regenerate --affected --base main --work <dir> --cache <dir>` (add `--lang` / `--theme`
   when only some variants are affected), and `media video render <id> --lang <l>` for the videos `media video status` reports.
   **Never** regenerate everything (`--force-all`) unless the owner asks for it explicitly. If regeneration is deferred (for example
   until a release), leave the variants `outdated` in the registry and say so.
7. **Validate:** `media validate` (and `media validate --published` when the screenshot branch is fetched); look at a sample of the
   regenerated images, at least one right-to-left (Arabic) variant.
8. **Update registries and indexes:** `media scan` after changing capture code or adding a screenshot; `media index` after editing
   the video registry. Commit the registries, indexes and `website/src/data/screenshots.json` with your change; images go to the
   `docs-screenshots` branch, video inputs to `media-assets`, renders to the `media-renders` release (the owner pushes).
9. **Keep the feature catalog current:** a new or changed page, section, element, setting or action gets its entry in
   `tools/media/catalog/features.jsonl` (`media catalog import-features`), then `media catalog link --auto` and `media catalog check`.
   Tutorials flagged `needs-regeneration` are re-recorded (or their flag is cleared with `media catalog confirm <asset>` after checking
   that the change does not show); never clear a flag without that check. `media catalog validate` must pass.
10. **Report** the affected, regenerated, preserved (no visual change), unchanged/skipped and failed assets, the catalog flags raised
   and cleared, and the stale translations raised, cleared and still open, with the numbers from the tool's output.

**Stable UI ids:** a page, section, element, setting, dialog or action of the feature catalog carries `data-ui-id="<catalog id>"` (not
the HTML `id`; repeated items add `data-ui-key="<item key>"`). Page ids come from the route (`/admin/ai-models` → `admin.ai-models`, `/` →
`home`), everything else nests below with dots (`admin.ai-models.loaded-card.eject`); the ids are the catalog's `features.jsonl` ids.
Never rename or remove an existing `data-ui-id` without changing the catalog in the same change. Capture code selects by
`[data-ui-id='…']`.

**Translations (every UI string has a stable id: its resx key):** the translation catalog (`tools/media/catalog/translations.jsonl`,
`TRANSLATIONS.md`, tables in the SQLite) records the English text every translation was made for. When you change an English text,
`media sync` marks every translation that did not change with it **stale** (`en_was` keeps the text it was made for).

- **Translate in the same change** whenever you can: change the English value and all eight translations together; `media sync` then
  records them as current. Before translating, read `media translations context <key>` (where the string appears: components,
  `data-ui-id`, features, screenshots, docs pages; placeholders and plural arguments; the translator note; the glossary terms with
  their approved translations) and keep the glossary's wording (`tools/media/catalog/glossary.jsonl`, `media translations glossary`).
- **Stale translations are gaps:** `media translations stale [--lang <code>]` lists them with the old and new English text. Re-translate
  them (the next `media sync` clears the mark), or, only after checking in that language that the translation still fits the new text
  (a typo or punctuation fix in English), `media translations confirm <key> --lang <code>` (a `Prefix*` pattern confirms several
  keys). Never confirm without that check. `media translations export --stale --lang <code> --out <file>` / `media translations import
  <file>` hand them to a translator with their context. Leave what you cannot translate stale and say so in your report.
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
