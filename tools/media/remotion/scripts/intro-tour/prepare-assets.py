"""Crops the raw UI captures of the intro tour into public/intro-tour/shots (WebP) and writes src/compositions/intro-tour/shots.ts.

Usage:
  python scripts/intro-tour/prepare-assets.py --captures <work>/docs-captures

The captures are the raw, unannotated English light screenshots that tools/showcase (--scenario docs) writes to
<work>/docs-captures before it composes the documentation images; take them fresh from the current build for every new cut:

  contextindex-showcase --scenario docs --docs-steps models,admin,workspace --langs en --themes light --only <the shots below>
      --reuse-data --work <work> --cache <cache> --site <scratch site>

Page captures are 1200 CSS px wide at device scale factor 2 (2400 px). Every page is cropped to its content area: the side navigation
(the first 500 px) and the top bar (the first 140 px) are left out, so no navigation entry of a plugin and no top-bar control of a
plugin shows. Crops are given in capture pixels; the scenes place overlays in the cropped pixels.
"""
import argparse
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "intro-tour"
CONTENT = (500, 140)  # left edge of the content area (after the side navigation) and its top (after the top bar)

# name -> (capture, (left, top, right, bottom) or None for the whole capture)
SHOTS = {
    "projects-list": ("projects/list.en.light.png", (500, 140, 2400, 2000)),
    # The wizard's title and description, and its code folders card (an accepted folder); not its steps and documentation folder,
    # which show the docs scenario's error state.
    "projects-wizard": ("projects/wizard-sources.en.light.png", (559, 186, 2334, 350)),
    "projects-sources": ("projects/wizard-sources.en.light.png", (562, 1039, 1462, 1791)),
    # The default file types, down to the documentation types (not the plugin note below them).
    "projects-filetypes": ("projects/wizard-filetypes.en.light.png", (0, 0, 904, 1020)),
    "indexing-page": ("indexing/page.en.light.png", (500, 140, 2400, 2100)),
    "indexing-run": ("indexing/run.en.light.png", (560, 180, 2340, 1966)),
    "overview-page": ("overview/page.en.light.png", (500, 140, 2400, 2800)),
    "overview-health": ("overview/health.en.light.png", None),
    "search-page": ("search/page.en.light.png", (500, 140, 2400, 2400)),
    "search-filters": ("search/filters.en.light.png", None),
    "graph-knowledge": ("graph/knowledge.en.light.png", (500, 140, 2400, 2400)),
    "explorer-entity": ("explorer/entity.en.light.png", (500, 140, 2400, 1500)),
    "impact-page": ("impact/page.en.light.png", (500, 140, 2400, 2400)),
    "impact-report": ("impact/report.en.light.png", (0, 0, 1776, 1300)),
    "chat-page": ("chat/page.en.light.png", (500, 140, 2400, 1800)),
    # The real answer: its first paragraphs and the code it quotes; then its cited passages and the footer (sources, speed).
    "chat-answer": ("chat/answer.en.light.png", (0, 0, 1228, 1160)),
    "chat-sources": ("chat/answer.en.light.png", (60, 1330, 1228, 2006)),
    # Status card down to the default model and the runtime: the GPU section below shows this machine's hardware.
    "ai-models-status": ("ai-models/status.en.light.png", (500, 140, 2400, 900)),
    "ai-models-loading": ("ai-models/card-loading.en.light.png", (0, 0, 1692, 175)),
    "ai-models-idle": ("ai-models/card-idle.en.light.png", (0, 0, 1692, 390)),
    "developers-page": ("developers/page.en.light.png", (500, 140, 2400, 2330)),
    # The first three rows of the MCP tools.
    "developers-tools": ("developers/page.en.light.png", (540, 2340, 2360, 3180)),
    "users-page": ("users/page.en.light.png", (500, 140, 2400, 3010)),
    # The title of the audit log, and a few events further down (API key revoked and created, a model download).
    "audit-page": ("audit/page.en.light.png", (500, 140, 2400, 520)),
    "audit-rows": ("audit/page.en.light.png", (560, 1985, 2340, 3000)),
}


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--captures", required=True, type=Path)
    p.add_argument("--only", help="comma-separated shot names")
    a = p.parse_args()
    out_dir = ROOT / "public" / ID / "shots"
    out_dir.mkdir(parents=True, exist_ok=True)
    only = set(a.only.split(",")) if a.only else None
    sizes = {}
    for name, (src, box) in SHOTS.items():
        path = a.captures / src
        if not path.exists() or (only and name not in only):
            existing = out_dir / f"{name}.webp"
            if existing.exists():
                sizes[name] = Image.open(existing).size
            else:
                print(f"{name}: missing {src}")
            continue
        im = Image.open(path).convert("RGB")
        if box:
            im = im.crop((box[0], box[1], min(box[2], im.width), min(box[3], im.height)))
        out = out_dir / f"{name}.webp"
        im.save(out, "WEBP", quality=92, method=6)
        sizes[name] = im.size
        print(f"{out.name}: {im.size[0]}x{im.size[1]}, {out.stat().st_size // 1024} KB")

    lines = [
        "// Generated by scripts/intro-tour/prepare-assets.py: the cropped captures in public/intro-tour/shots and their sizes. Do not edit.",
        "export const SHOTS = {",
    ]
    for name in SHOTS:
        if name in sizes:
            w, h = sizes[name]
            lines.append(f"  '{name}': {{file: 'shots/{name}.webp', w: {w}, h: {h}}},")
    lines += ["} as const;", "", "export type ShotName = keyof typeof SHOTS;", ""]
    (ROOT / "src" / "compositions" / ID / "shots.ts").write_text("\n".join(lines), encoding="utf-8")


if __name__ == "__main__":
    main()
