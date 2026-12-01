# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Copies some captures (PNG + manifest entries) of a docs work folder into a sample work folder, to compose them with
# --compose-only --work <sample-work> --site <sample-site> without touching docs-site/.
# Usage: python sample-captures.py <work> <sample-work> <prefix>[,<prefix>...]   (prefixes of <name>.<lang>.<theme>, e.g. chat/answer)
import json
import os
import shutil
import sys

work, sample, prefixes = sys.argv[1], sys.argv[2], [p for p in sys.argv[3].split(",") if p]
source = os.path.join(work, "docs-captures")
target = os.path.join(sample, "docs-captures")
with open(os.path.join(source, "manifest.json"), encoding="utf-8") as f:
    manifest = json.load(f)
chosen = {key: entry for key, entry in manifest.items() if any(key.startswith(p) for p in prefixes)}
for entry in chosen.values():
    destination = os.path.join(target, entry["file"])
    os.makedirs(os.path.dirname(destination), exist_ok=True)
    shutil.copyfile(os.path.join(source, entry["file"]), destination)
os.makedirs(target, exist_ok=True)
with open(os.path.join(target, "manifest.json"), "w", encoding="utf-8") as f:
    json.dump(dict(sorted(chosen.items())), f)
print(f"{len(chosen)} captures copied to {target}")
