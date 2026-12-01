<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Diagrams

Hand-drawn diagrams in the [Excalidraw](https://excalidraw.com) style. Each `<name>.excalidraw` scene is the source; the
`<name>-light.svg` and `<name>-dark.svg` files are exported from it for light and dark pages (for example a `<picture>` with
`prefers-color-scheme`).

| Scene | Shows |
|---|---|
| `how-it-works.excalidraw` | How it works: your sources (code, documentation, database schemas) → ContextIndex on your machine (analyze, local embeddings, index + knowledge graph with certainty) → who uses it (you in the web UI and CLI, AI coding agents over MCP and the HTTP API), answers cited to file and line. |

## Edit

1. Open [excalidraw.com](https://excalidraw.com), *Open* (Ctrl+O) the `.excalidraw` file, edit it, and *Save to…* the same file.
2. Draw in the **light palette** only; the dark SVG swaps these colours (the `DARK` table in `export.mjs`, brand colours from
   [docs/brand](../../brand/README.md)). A colour that is not in the table stays the same in both variants.

| Use | Light | Dark |
|---|---|---|
| Background | `#ffffff` | `#0d1117` |
| Ink (text, outlines, arrows) | `#0f1420` | `#e6e8ee` |
| Muted text | `#5b6475` | `#a9b1c2` |
| Teal (your machine, pipeline) | `#0e8f7e`, text `#0a7466` | `#5eead4` |
| Teal fills (zone, cards) | `#f4fbfa`, `#e3f5f2` | `#0e1a1c`, `#142b2e` |
| Violet (people and agents) | `#6d4fd8`, fill `#f1edfd` | `#a78bfa`, fill `#1e1936` |
| Neutral card fill | `#eef1f5` | `#171d26` |

Text is Excalifont (Excalidraw's hand-drawn font); keep text at 24 or larger so it stays readable at the README width (~880 px).

## Export

`export.mjs` renders every scene in this folder with the real Excalidraw renderer (`@excalidraw/excalidraw` 0.18.1 from a CDN) in
headless Microsoft Edge. Fonts are embedded as subset `data:` URLs, so the SVGs have no external references or scripts and render
as an `<img>` on GitHub. The script fails if an SVG references anything external.

```bash
npm install --prefix "$TMPDIR/diagrams" playwright-core@1.57.0
PLAYWRIGHT_CORE="$TMPDIR/diagrams/node_modules/playwright-core" node docs/images/diagrams/export.mjs --png "$TMPDIR/diagrams/preview"
```

`--png <dir>` (optional) also writes PNG previews at 880 px on GitHub's light and dark backgrounds; look at both before
committing. Set `PLAYWRIGHT_CHANNEL=chrome` to use Google Chrome instead of Edge. Do not commit the previews.
