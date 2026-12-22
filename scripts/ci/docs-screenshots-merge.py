# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
"""Merges the results of the jobs of .github/workflows/docs-screenshots.yml (no dependencies).

Each job generated one language and one theme and left a fragment folder: fragment.json ({"lang", "theme"}), its registry
(screenshots.registry.json), its site metadata (screenshots.json) and the images it changed (images/img/docs/...).
- registry: the variant lines of the fragment's language and theme replace those of the base registry (the registry writes one line per
  variant: '"<lang>.<theme>": { "file": "img/docs/..." ... }'); every other line stays the base's;
- site metadata: the entries <id> -> <lang> -> <theme> of the fragment replace the base's;
- images: each image is checked against the registry (a known variant of the fragment's language and theme) and copied to
  --images <dir> under the registry's own path; <dir>/manifest.json names the run, the commit and per language each image with its
  SHA-256 and size (scripts/docs-images/publish-run-images.mjs checks the images against it).
Usage: python3 scripts/ci/docs-screenshots-merge.py --fragments <dir> [--images <dir>]
       (base: tools/media/screenshots/screenshots.registry.json and docs-site/src/data/screenshots.json, rewritten in place)
"""
import argparse
import hashlib
import json
import os
import pathlib
import re
import shutil
import sys

REGISTRY = pathlib.Path("tools/media/screenshots/screenshots.registry.json")
METADATA = pathlib.Path("docs-site/src/data/screenshots.json")
THEMES = ("light", "dark")
VARIANT = re.compile(r'^\s*"([a-z]{2})\.(light|dark)": \{ "file": "(img/docs/[a-z0-9-]+/[a-z0-9-]+\.[a-z]{2}\.(?:light|dark)\.webp)"')


def read(path):
    return path.read_text(encoding="utf-8")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--fragments", required=True)
    parser.add_argument("--images")
    args = parser.parse_args()

    base_text = read(REGISTRY)
    newline = "\r\n" if "\r\n" in base_text else "\n"
    registry = json.loads(base_text)
    codes = [language["code"] for language in registry["languages"]]
    # Every variant file of the registry, by (lang, theme): the only paths an image may be copied to.
    files = {}
    for shot in registry["shots"]:
        for key, entry in shot["variants"].items():
            files.setdefault(tuple(key.split(".", 1)), set()).add(entry["file"])
    metadata = json.loads(read(METADATA))
    lines = base_text.split(newline)
    index = {}
    for number, line in enumerate(lines):
        match = VARIANT.match(line)
        if match:
            index[match.group(3)] = number

    images_root = pathlib.Path(args.images).resolve() if args.images else None
    copied = {}
    summary = []
    # At any depth: the download action gives each artifact its own folder, but a single one none.
    for info_file in sorted(pathlib.Path(args.fragments).rglob("fragment.json")):
        folder = info_file.parent
        info = json.loads(read(info_file))
        # The fragment's language and theme, rebuilt from the registry's codes and the fixed themes.
        lang = next((code for code in codes if code == info.get("lang")), None)
        theme = next((t for t in THEMES if t == info.get("theme")), None)
        if lang is None or theme is None:
            print(f"skipped a fragment with an unknown language or theme: {folder.name}", file=sys.stderr)
            continue
        fragment_lines = read(folder / "screenshots.registry.json").splitlines()
        taken = 0
        for line in fragment_lines:
            match = VARIANT.match(line)
            if match and match.group(1) == lang and match.group(2) == theme and match.group(3) in index:
                lines[index[match.group(3)]] = line.rstrip("\r\n")
                taken += 1
        entries = 0
        fragment_metadata = json.loads(read(folder / "screenshots.json"))
        for shot_id, by_language in fragment_metadata.items():
            entry = by_language.get(lang, {}).get(theme)
            if entry is not None:
                metadata.setdefault(shot_id, {}).setdefault(lang, {})[theme] = entry
                entries += 1
        images = 0
        allowed = files.get((lang, theme), set())
        source_root = (folder / "images").resolve()
        if images_root is not None and source_root.is_dir():
            for source in sorted(source_root.rglob("*.webp")):
                relative = source.relative_to(source_root).as_posix()
                # The registry's own path string, never the file name found on disk.
                known = next((f for f in allowed if f == relative), None)
                if known is None or source.is_symlink():
                    print(f"skipped an image that is not a variant of {lang}.{theme} in the registry", file=sys.stderr)
                    continue
                destination = (images_root / known).resolve()
                if not destination.is_relative_to(images_root):
                    continue
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, destination)
                content = destination.read_bytes()
                copied.setdefault(lang, {})[known] = {"file": known, "sha256": hashlib.sha256(content).hexdigest(), "bytes": len(content)}
                images += 1
        summary.append(f"{lang}.{theme}: {taken} registry lines, {entries} metadata entries, {images} changed images")

    if not summary:
        print("no fragments: no job left a result", file=sys.stderr)
        sys.exit(1)
    REGISTRY.write_text(newline.join(lines), encoding="utf-8", newline="")
    METADATA.write_text(json.dumps(metadata, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    if images_root is not None:
        images_root.mkdir(parents=True, exist_ok=True)
        manifest = {"run": os.environ.get("GITHUB_RUN_ID", ""), "commit": os.environ.get("GITHUB_SHA", ""),
                    "images": {lang: [copied[lang][file] for file in sorted(copied[lang])] for lang in codes if lang in copied}}
        (images_root / "manifest.json").write_text(json.dumps(manifest, indent=1) + "\n", encoding="utf-8")
        entries = [entry for images in copied.values() for entry in images.values()]
        summary.append(f"changed images: {len(entries)}, {sum(entry['bytes'] for entry in entries) / 1e6:.1f} MB")
    print("\n".join(summary))


if __name__ == "__main__":
    main()
