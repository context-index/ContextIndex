# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Converts every WebP under a folder into PNG files in another folder (flat names a_b.en.light.png), for viewers without WebP.
# Usage: python webp-to-png.py <webp root> <png folder>   (needs Pillow). Never commit the output.
import os
import sys

from PIL import Image

src, dst = sys.argv[1], sys.argv[2]
os.makedirs(dst, exist_ok=True)
for root, _, files in os.walk(src):
    for f in files:
        if f.endswith(".webp"):
            name = os.path.relpath(os.path.join(root, f), src).replace(os.sep, "_")[:-5] + ".png"
            image = Image.open(os.path.join(root, f))
            image.save(os.path.join(dst, name))
            print(name, image.size)
