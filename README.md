# ContextIndex documentation screenshots

This orphan branch holds only the screenshots of the documentation site (`website/` on `main`), so that the images, which change with
every UI change and exist in nine languages and two themes, never enter the history of `main`.

- Layout: `img/docs/<name>.<lang>.<theme>.webp`, the path the site serves them at. `lang` is one of `en`, `de`, `fr`, `es`, `it`, `pt`,
  `tr`, `el`, `ar`; `theme` is `light` or `dark`.
- Written by the screenshot generator (`tools/showcase`, `--scenario docs`) on `main`. Their sizes and numbered marks are in
  `website/src/data/screenshots.json` on `main`: push this branch first, then the `main` commit with the matching `screenshots.json`.
- To build or preview the site: `npm run fetch-screenshots` in `website/` (a copy of `img/docs` in `website/screenshots`). To generate
  and commit screenshots: `npm run fetch-screenshots -- --worktree` (a worktree of this branch in `website/screenshots`).

See `website/README.md` ("Screenshots") on `main`.
