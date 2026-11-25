# Instructions for AI agents

## Screenshots and videos (mandatory when you change the UI)

**Run `media sync` before committing any change to the product** (`dotnet run --project tools/media/ContextIndex.Media -- sync`, or
`--base main` for a whole branch) and commit what it writes (`tools/media/**`) with the change. It marks the affected screenshots,
videos and tutorials, updates the feature catalog (SQLite, JSON Lines, CATALOG.md) and lists the gaps you must close: a `data-ui-id`
without a catalog entry (an error: `media validate` fails), changed components without a catalog entry or without a `data-ui-id`, and
missing translations of new strings (every UI language needs every key). The opt-in hook `git config core.hooksPath tools/media/hooks`
runs it for you.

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
10. **Report** the affected, regenerated, preserved (no visual change), unchanged/skipped and failed assets, and the catalog flags raised
   and cleared, with the numbers from the tool's output.

**Stable UI ids:** a page, section, element, setting, dialog or action of the feature catalog carries `data-ui-id="<catalog id>"` (not
the HTML `id`; repeated items add `data-ui-key="<item key>"`). Page ids come from the route (`/admin/ai-models` → `admin.ai-models`, `/` →
`home`), everything else nests below with dots (`admin.ai-models.loaded-card.eject`); the ids are the catalog's `features.jsonl` ids.
Never rename or remove an existing `data-ui-id` without changing the catalog in the same change. Capture code selects by
`[data-ui-id='…']`.

**Catalog storage:** `tools/media/catalog/media-catalog.sqlite` is committed and rebuilt by the tool; never edit it by hand without
`media catalog export`. On a merge conflict in it, resolve the JSON Lines and run `media catalog build`.

`media <command>` is `dotnet run --project tools/media/ContextIndex.Media -- <command>` (also `pwsh tools/media/media.ps1` and
`bash tools/media/media.sh`). New screenshots need a capture call in `tools/showcase/Docs` (see `tools/showcase/README.md`), then
`media scan` and `media regenerate --missing`. Prefer `data-testid` selectors in capture code; they map a screenshot to its component.
