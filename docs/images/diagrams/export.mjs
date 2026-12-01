// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// Exports every *.excalidraw scene in this folder to <name>-light.svg and <name>-dark.svg with the real
// Excalidraw renderer (pinned version from a CDN) in a headless browser. Fonts are embedded as subset
// data: URLs, so the SVGs render the same as an <img> on GitHub (no external URLs, no scripts).
//
// The scene is drawn in the light palette; the dark variant swaps each colour through DARK below.
// Usage (see README.md in this folder):
//   npm install --prefix <tmp> playwright-core@1.57.0
//   PLAYWRIGHT_CORE=<tmp>/node_modules/playwright-core node docs/images/diagrams/export.mjs [--png <dir>]
import { createRequire } from "node:module";
import { readdirSync, readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { dirname, join, basename } from "node:path";
import { fileURLToPath } from "node:url";

const EXCALIDRAW = "0.18.1";
const REACT = "19.2.0";
const here = dirname(fileURLToPath(import.meta.url));
const pngDir = process.argv.includes("--png") ? process.argv[process.argv.indexOf("--png") + 1] : null;

// Light palette (brand tokens, docs/brand/README.md) -> dark palette. GitHub's page backgrounds.
const DARK = {
  "#ffffff": "#0d1117", // background
  "#0f1420": "#e6e8ee", // ink -> paper
  "#5b6475": "#a9b1c2", // muted text
  "#0e8f7e": "#5eead4", // teal -> mint (frame)
  "#0a7466": "#5eead4", // teal text -> mint
  "#f4fbfa": "#0e1a1c", // "your machine" zone
  "#e3f5f2": "#142b2e", // teal card fill
  "#6d4fd8": "#a78bfa", // deep violet -> violet
  "#f1edfd": "#1e1936", // violet card fill
  "#eef1f5": "#171d26", // neutral card fill
};

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_CORE || "playwright-core");

const html = `<!doctype html><html><head><meta charset="utf-8">
<script>window.EXCALIDRAW_ASSET_PATH="https://unpkg.com/@excalidraw/excalidraw@${EXCALIDRAW}/dist/prod/";</script>
</head><body><script type="module">
window.X = await import("https://esm.sh/@excalidraw/excalidraw@${EXCALIDRAW}?deps=react@${REACT},react-dom@${REACT}");
window.ready = true;
</script></body></html>`;

const browser = await chromium.launch({ channel: process.env.PLAYWRIGHT_CHANNEL || "msedge" });
const page = await browser.newPage();
await page.setContent(html);
await page.waitForFunction(() => window.ready, null, { timeout: 120000 });

for (const file of readdirSync(here).filter(f => f.endsWith(".excalidraw"))) {
  const name = basename(file, ".excalidraw");
  const scene = JSON.parse(readFileSync(join(here, file), "utf8"));
  for (const variant of ["light", "dark"]) {
    const map = variant === "dark" ? DARK : {};
    const svg = await page.evaluate(async ({ scene, map }) => {
      const { exportToSvg, restoreElements } = window.X;
      const swap = c => map[(c || "").toLowerCase()] ?? c;
      const elements = restoreElements(scene.elements, null).map(e =>
        ({ ...e, strokeColor: swap(e.strokeColor), backgroundColor: swap(e.backgroundColor) }));
      const el = await exportToSvg({
        elements,
        appState: { exportBackground: true, viewBackgroundColor: swap(scene.appState?.viewBackgroundColor || "#ffffff"),
                    exportWithDarkBackground: false, exportEmbedScene: false },
        files: scene.files || null,
        exportPadding: 24,
      });
      return el.outerHTML;
    }, { scene, map });
    const external = svg.match(/(?:href|src|url)\s*[=(]\s*["']?https?:/g);
    if (external || /<script/i.test(svg)) throw new Error(`${name}-${variant}.svg references external resources or scripts`);
    const out = join(here, `${name}-${variant}.svg`);
    writeFileSync(out, svg);
    console.log(`${out} (${Math.round(svg.length / 1024)} KB)`);

    if (pngDir) {
      // Preview at GitHub README width, as an <img> on GitHub's page background.
      mkdirSync(pngDir, { recursive: true });
      const bg = variant === "dark" ? "#0d1117" : "#ffffff";
      const preview = await browser.newPage({ viewport: { width: 940, height: 800 } });
      await preview.setContent(`<body style="margin:0;padding:30px;background:${bg}">
        <img id="d" style="width:880px;display:block" src="data:image/svg+xml;base64,${Buffer.from(svg).toString("base64")}"></body>`);
      await preview.waitForFunction(() => document.getElementById("d").complete);
      await preview.locator("#d").screenshot({ path: join(pngDir, `${name}-${variant}.png`) });
      await preview.close();
    }
  }
}
await browser.close();
