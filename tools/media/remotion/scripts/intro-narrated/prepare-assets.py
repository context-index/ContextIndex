"""Copies the brand files and fonts and crops the raw UI captures into public/.

Usage:
  python scripts/prepare-assets.py --repo <ContextIndex checkout> --captures <docs-captures folder>

The captures are the raw, unannotated screenshots that tools/showcase (--scenario docs) writes to
<work>/docs-captures before it composes the documentation images (those have numbered marks and
frames baked in, which would look wrong in a video). Every capture is 1200 CSS px wide at device
scale factor 2 (2400 px). Crops are given in capture pixels.
"""
import argparse
import shutil
from pathlib import Path

from PIL import Image

# name -> (capture, (left, top, right, bottom))
SHOTS = {
    "overview": ("overview/page.en.dark.png", (0, 0, 2400, 2300)),
    "system-monitor": ("system-monitor/page.en.dark.png", (0, 0, 2400, 1500)),
    "search": ("search/page.en.dark.png", (0, 0, 2400, 2160)),
    "chat": ("chat/page.en.dark.png", (0, 0, 2400, 1800)),
    "models": ("ai-models/status.en.dark.png", (0, 0, 2400, 2362)),
}

FONTS = [
    "space-grotesk-latin.woff2", "inter-latin.woff2", "jetbrains-mono-latin.woff2",
    "OFL-SpaceGrotesk.txt", "OFL-Inter.txt", "OFL-JetBrainsMono.txt",
]

BRAND = ["contextindex-lockup-horizontal-dark.svg", "contextindex-mark-dark.svg", "contextindex-assistant-dark.svg"]


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--repo", required=True, type=Path)
    p.add_argument("--captures", required=True, type=Path)
    a = p.parse_args()
    public = Path(__file__).resolve().parents[2] / "public" / "intro-narrated"
    (public / "shots").mkdir(parents=True, exist_ok=True)
    (public / "fonts").mkdir(parents=True, exist_ok=True)
    (public / "brand").mkdir(parents=True, exist_ok=True)

    for f in FONTS:
        shutil.copyfile(a.repo / "src/ContextIndex.Web/wwwroot/fonts" / f, public / "fonts" / f)
    for f in BRAND:
        shutil.copyfile(a.repo / "docs/brand" / f, public / "brand" / f)

    for name, (src, box) in SHOTS.items():
        im = Image.open(a.captures / src).convert("RGB").crop(box)
        out = public / "shots" / f"{name}.webp"
        im.save(out, "WEBP", quality=92, method=6)
        print(f"{out.name}: {im.size[0]}x{im.size[1]}, {out.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
