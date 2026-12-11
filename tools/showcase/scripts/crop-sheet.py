# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Puts crops or whole images side by side (or stacked) into one PNG, to inspect markers closely next to the text around them.
# Usage: python crop-sheet.py <out.png> [--stack] [--zoom 1.5] <file>[@x0,y0,x1,y1] ...   (image pixels; needs Pillow; WebP or PNG)
import sys

from PIL import Image

args = sys.argv[2:]
stack = "--stack" in args
zoom = 1.0
if "--zoom" in args:
    at = args.index("--zoom")
    zoom = float(args[at + 1])
    del args[at:at + 2]
parts = []
for spec in (a for a in args if a != "--stack"):
    path, _, box = spec.partition("@")
    image = Image.open(path).convert("RGB")
    if box:
        image = image.crop(tuple(int(v) for v in box.split(",")))
    if zoom != 1.0:
        image = image.resize((int(image.width * zoom), int(image.height * zoom)))
    parts.append(image)
gap = 12
if stack:
    size = (max(p.width for p in parts), sum(p.height for p in parts) + gap * (len(parts) - 1))
else:
    size = (sum(p.width for p in parts) + gap * (len(parts) - 1), max(p.height for p in parts))
sheet = Image.new("RGB", size, (128, 128, 128))
offset = 0
for p in parts:
    sheet.paste(p, (0, offset) if stack else (offset, 0))
    offset += (p.height if stack else p.width) + gap
sheet.save(sys.argv[1])
