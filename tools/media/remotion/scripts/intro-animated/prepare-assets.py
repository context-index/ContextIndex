"""Crops the raw UI captures into public/shots (WebP).

Usage:
  python scripts/prepare-assets.py --captures <work>/docs-captures

The captures are the raw, unannotated English dark screenshots that tools/showcase (--scenario docs) writes to
<work>/docs-captures before it composes the documentation images. Every page capture is 1200 CSS px wide at device scale
factor 2 (2400 px). Crops are given in capture pixels; the scenes place overlays in the same pixels.
"""
import argparse
from pathlib import Path

from PIL import Image

# name -> (capture, (left, top, right, bottom))
SHOTS = {
    "overview": ("overview/page.en.dark.png", (0, 0, 2400, 2700)),
    "system-monitor": ("system-monitor/page.en.dark.png", (0, 0, 2400, 1500)),
    "indexing": ("indexing/page.en.dark.png", (0, 0, 2400, 1900)),
    "search": ("search/page.en.dark.png", (0, 0, 2400, 2600)),
    "graph": ("graph/knowledge.en.dark.png", (0, 0, 2400, 3000)),
    "impact": ("impact/page.en.dark.png", (0, 0, 2400, 2494)),
    "chat": ("chat/page.en.dark.png", (0, 0, 2400, 1800)),
    "developers": ("developers/page.en.dark.png", (0, 0, 2400, 3300)),
    "hardware": ("embeddings/hardware.en.dark.png", (0, 0, 2400, 1900)),
}


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--captures", required=True, type=Path)
    a = p.parse_args()
    out_dir = Path(__file__).resolve().parents[2] / "public" / "intro-animated" / "shots"
    out_dir.mkdir(parents=True, exist_ok=True)
    for name, (src, box) in SHOTS.items():
        im = Image.open(a.captures / src).convert("RGB").crop(box)
        out = out_dir / f"{name}.webp"
        im.save(out, "WEBP", quality=92, method=6)
        print(f"{out.name}: {im.size[0]}x{im.size[1]}, {out.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
