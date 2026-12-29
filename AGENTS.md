<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Instructions for AI agents

- every new file starts with the licence header (scripts/licence-headers.ps1). It is added automatically on commit by the tracked hook:
  `git config core.hooksPath scripts/git-hooks` (once per clone; `CONTEXTINDEX_MEDIA_HOOK=1` also runs the media sync hook). By hand:
  `python3 tools/release/licence_headers.py --fix <paths>` (no paths: the staged files)
- never credit an AI coding assistant or vendor as an author, co-author, reviewer or contributor (no vendor-crediting commit trailer,
  no "built with an AI tool" line, no session link, or similar), and never add such wording to a tracked file or a PR/issue comment.
  Two layers enforce this: the same `scripts/git-hooks` (`commit-msg`, `pre-push`) catch most of it locally before it is even
  committed or pushed (bypassable with `--no-verify`, so not sufficient alone); `scripts/check-ai-attribution.sh` runs in CI on every
  PR against the full history and every tracked file and is the real, unbypassable backstop. A commit whose own purpose is to name
  these tools or describe this exact check (such as this feature's own commits, or this file) is a known, accepted exception to the
  local hooks only — push it with `--no-verify`; CI still excludes only the scanner script's own path, never commit metadata or this
  file, so writing about the check elsewhere still needs the same care this paragraph takes to avoid the literal patterns it looks for.

## UI rules (mandatory, owner decision 2026-11-30)

- **The app shell is never reloaded on navigation.** The top bar and the side navigation stay mounted while the page changes: their scroll
  position, collapsed groups and selection persist, and new pages render only inside the main area (no full page reload, no remount of the
  layout, no jump of the menu). Keep it that way in every change.
- Reuse the existing components in `src/ContextIndex.Web/Components/UI` (tabs, callouts, dialogs, loaders, language picker, theme toggle)
  and the `--ci-*` design tokens; never introduce a new visual style. Surfaces outside the dashboard (performance report, ContextIndex Cloud
  pages, e-mails) copy the dashboard component 1:1.
- Every page, section, setting, dialog and action carries its `data-ui-id` (see below); settings pages keep save, discard and field errors
  reachable; loaders follow the motion rules of the design system page.
- The full handbook with HTML and CSS examples (shell, page anatomy, settings pages, motion, sizes, RTL, accessibility, colours) is kept in
  the maintainers' design repository (`docs/UI-CONCEPTS.md`, `docs/UI-STYLE.md`, `docs/EXAMPLES.md`); the public summary is the design
  system page of the documentation site.

## Translate every ticket immediately (owner decision 2026-11-27)

Every new or changed text is translated **in the same ticket**, into all eight other languages (ar, de, el, es, fr, it, pt, tr):

- **UI strings, API and CLI reference texts and documentation pages:** add the key to `SharedResource.resx` / `ApiDocs.resx` **and** to
  every `SharedResource.<code>.resx` / `ApiDocs.<code>.resx`, the CLI texts to every `CliReference/Translations/<code>.json`, and every
  new or changed docs page to `docs-site/i18n/<code>/...`. Then regenerate the API and CLI reference pages in every language with their
  generators (`CONTEXTINDEX_API_REFERENCE_OUT`, `CONTEXTINDEX_UPDATE_CLI_DOCS=1`).
- **Changing an English text:** re-translate its translations in the same change, so nothing is left stale.
- **How:** read `media translations context <key>` first and keep the glossary (`tools/media/catalog/glossary.jsonl`); placeholders,
  plural forms and `ci-ui` quotes must match. Arabic: fluent Modern Standard Arabic, no literal possessives, "code" = "Ø§Ù„ÙƒÙˆØ¯ Ø§Ù„Ø¨Ø±Ù…Ø¬ÙŠ",
  "Edition" = "Ø§Ù„Ø¥ØµØ¯Ø§Ø±" (with a version next to it: version = "Ø±Ù‚Ù… Ø§Ù„Ø¥ØµØ¯Ø§Ø±"). German: informal "du".
- **Check:** `media sync`, `media translations status` and the translation and style tests with **`CONTEXTINDEX_STRICT_TRANSLATIONS=1`**:
  the ticket's keys and pages are neither pending nor stale. Never copy the English text into a translation file.
- The pending-translation mechanism (`tests/Shared/PendingTranslations.cs`, `PendingTranslations.SkipIfUiTextPending`) stays as a safety
  net for older keys; it is not a reason to leave a new key untranslated.
- **Screenshot and video generation stays deferred** to the pre-public pass: do not run `media regenerate`; run
  `media sync`, which leaves the affected variants `outdated`. **Capture definitions are not deferred:** every new or changed page,
  section, card, setting or dialog gets its capture call in `tools/showcase/Docs`, its catalog entry and `data-ui-id` in the same ticket
  (then `media scan`), so the missing screenshot is registered.
- **Tests per ticket:** run the tests of the feature (its test classes, the translation tests for its keys, the parity tests when it adds
  operations). The full suites run after several features are merged.

## Screenshots and videos (mandatory when you change the UI)

**Read `tools/showcase/LESSONS.md` before any capture or regeneration, run its pilot gate before every batch, and add every new mistake there in the same commit as its fix.**

**Run `media sync` before committing any change to the product** (`dotnet run --project tools/media/ContextIndex.Media -- sync`, or
`--base main` for a whole branch) and commit what it writes (`tools/media/**`) with the change. It marks the affected screenshots and catalog entries, updates the feature catalog (SQLite, JSON Lines, CATALOG.md) and lists the gaps you must close: a `data-ui-id`
without a catalog entry (an error: `media validate` fails), changed components without a catalog entry or without a `data-ui-id`. It
also lists pending translations (keys only English has) and stale translations: no error until the pre-public pass (above). The opt-in
hook `git config core.hooksPath tools/media/hooks` runs it for you.

The documentation screenshots are generated from the real application and tracked in registries
(`tools/media/README.md`). Whenever you modify the UI (components, style sheets, design tokens, scripts, fonts, icons, UI strings in any
language) or the screenshot generator (`tools/showcase`):

1. **Inspect the registries first:** `tools/media/screenshots/SCREENSHOT_INDEX.md`, or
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
   variants are affected). **Never** regenerate
   everything (`--force-all`) unless the owner asks for it explicitly.
7. **Validate:** `media validate` (and `media validate --published` when the images are fetched: `npm run fetch-screenshots`); after a regeneration look at
   a sample of the regenerated images, at least one right-to-left (Arabic) variant.
8. **Update registries and indexes:** `media scan` after changing capture code or adding a screenshot. Commit the registries, indexes and `docs-site/src/data/screenshots.json` with your change; images go to the
   branch `work` of the images repository `context-index/contextindex-docs-screenshots` (the generator's working set; the documentation shows
   the published set, one tag per release: `docs-site/README.md`, "Screenshots"), never to a branch of this repository; video inputs (footage, voice takes, stills) to the `media-assets` branch and renders to the
   `media-renders` release, both of the private repository `context-index/ContextIndex-Media-Production` (never a branch or release
   of this repository: it becomes public; the owner pushes).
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
