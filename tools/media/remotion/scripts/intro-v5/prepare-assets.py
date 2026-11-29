"""Prepare v5's inputs from an owner-approved English Dark Mode showcase run."""
import argparse
import runpy
import shutil
from pathlib import Path

from PIL import Image

PROJECT = Path(__file__).resolve().parents[2]
# Use the same capture-space coordinates as the approved dark tour.
TOUR_CROPS = runpy.run_path(str(PROJECT / "scripts/intro-tour/prepare-assets.py"))["SHOTS"]
WEBP_SHOTS = ("indexing-run", "search-page", "chat-page", "chat-answer", "chat-sources",
              "explorer-entity", "ai-models-loading", "developers-tools")
RAW_SHOTS = {"runtime-status.png": "ai-models/status", "runtime-idle.png": "ai-models/card-idle"}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--captures", type=Path, required=True)
    parser.add_argument("--check-only", action="store_true", help="check the raw files and crop bounds without writing images")
    args = parser.parse_args()
    destination = PROJECT / "public/intro-v5/shots"
    jobs = [(f"{name}.webp", *TOUR_CROPS[name]) for name in WEBP_SHOTS]
    jobs.extend((name, capture, None) for name, capture in RAW_SHOTS.items())
    # Validate every input before replacing any prepared shot. No light-theme fallback.
    for name, capture, box in jobs:
        path = args.captures / f"{capture}.en.dark.png"
        with Image.open(path) as im:
            if box and (im.width < box[2] or im.height < box[3]):
                parser.error(f"{path}: {im.size} does not cover the {name} crop {box}")
    if args.check_only:
        print(f"{len(jobs)} dark image inputs cover their required crops.")
        return
    destination.mkdir(parents=True, exist_ok=True)
    for name, capture, box in jobs:
        path = args.captures / f"{capture}.en.dark.png"
        target = destination / name
        if box is None:
            shutil.copyfile(path, target)
        else:
            with Image.open(path) as im:
                im.convert("RGB").crop(box).save(target, "WEBP", quality=92, method=6)
        print(f"{capture}.en.dark.png -> {name}")


if __name__ == "__main__":
    main()
