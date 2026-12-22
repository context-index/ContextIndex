# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
"""Plans a run of .github/workflows/docs-screenshots.yml (no dependencies).

Reads the inputs from environment variables, checks every one against the registry or a fixed allow-list and rebuilds the outputs
from those constants (an input value never reaches the output as it was given):
  IN_LANGUAGES  comma list of language codes of the registry, or "all"
  IN_THEMES     comma list of light, dark
  IN_IDS        comma list of screenshot ids; an entry ending in "/" or "-" is a prefix; empty: every screenshot
  IN_EXCLUDE    comma list like IN_IDS; the words "gpu" and "postgres" stand for the groups below
  IN_SELECTION  outdated (outdated, failed and missing variants) or full (every selected variant)
  IN_TARGET     the screenshot branch the images go to (TARGETS)
Writes key=value lines for $GITHUB_OUTPUT to stdout (matrix, ids, selection, target, seed, count) and a summary to stderr.
Usage: python3 scripts/ci/docs-screenshots-plan.py >> "$GITHUB_OUTPUT"
"""
import json
import os
import pathlib
import re
import sys

REGISTRY = pathlib.Path("tools/media/screenshots/screenshots.registry.json")
THEMES = ("light", "dark")
SELECTIONS = ("outdated", "full")
# The real branch and the trial branch (the branch ruleset admits pushes without a pull request only to docs-screenshots and maintainer/**).
TARGETS = ("maintainer/docs-screenshots-trial", "docs-screenshots")
# Screenshots that show the GPU of the generating machine (the ai-models pages: accelerators, layers on the GPU, the GPU panel) or a chat
# answer of a local model on the GPU with its accelerator and speed (tools/showcase/README.md, owner decision 2026-12-16). A hosted
# runner has no GPU: these would show the CPU. Conservative: every chat screenshot is in the group.
GPU = (
    "ai-models/", "chat/", "troubleshooting/gpu-off",
    # The machine itself: its processor, memory, GPUs and NPU, and the model cards that say what runs on them (trial of 2026-12-18).
    "system-monitor/", "settings/resource-limits", "settings/tab-indexing-search", "embeddings/page", "embeddings/tab-models",
    "embeddings/model-card", "embeddings/hardware", "embeddings/accelerators", "embeddings/calibration", "embeddings/tab-acceleration",
    "embeddings/catalog-compatibility", "embeddings/downloading",
    # DocsPartC.Developers.cs waits for a GPU's entry on the acceleration card, also when that screenshot is not selected; without a GPU the
    # wait times out and the rest of its area is not captured. These can leave the group once the capture code skips that wait.
    "plugins/acceleration", "plugins/catalog-locked", "plugins/data", "plugins/data-", "plugins/host-version", "plugins/incompatible-dialog",
    "plugins/store-untested", "plugin-ui/", "license/page", "updates/page", "updates/save-bar", "updates/settings", "updates/tab-",
    "usage-statistics/last-sent", "usage-statistics/page", "usage-statistics/settings", "usage-statistics/status",
)
# Screenshots that need a PostgreSQL server with pgvector (--postgres-admin): the setup step's PostgreSQL states, the troubleshooting checks
# and the database connections the admin step seeds (without a server the pages show an empty form instead of failing).
POSTGRES = (
    "setup/checks-no-createdb", "setup/checks-no-pgvector", "setup/postgres-refused", "setup/postgres-test-failed",
    "troubleshooting/checks-", "database-connections/", "projects/database", "projects/change-database",
)
GROUPS = {"gpu": GPU, "postgres": POSTGRES}
# The capture steps that need the working installation of the models step in the work folder (tools/media MediaConfig.Capture).
NEEDS_MODELS = {"admin", "workspace", "troubleshooting"}
FILTER = re.compile(r"[a-z0-9][a-z0-9-]*(/[a-z0-9-]*)?")


def fail(message):
    print(f"docs-screenshots-plan: {message}", file=sys.stderr)
    sys.exit(1)


def items(name):
    return [part.strip() for part in os.environ.get(name, "").split(",") if part.strip()]


def matches(entry, shot_id):
    return shot_id == entry or entry.endswith(("/", "-")) and shot_id.startswith(entry)


def filters(name, ids, groups):
    result = []
    for entry in items(name):
        if groups and entry in GROUPS:
            result.extend(GROUPS[entry])
            continue
        if not FILTER.fullmatch(entry):
            fail(f"{name}: an entry is not a screenshot id or prefix (letters, digits, '-', one '/')")
        if not any(matches(entry, shot_id) for shot_id in ids):
            fail(f"{name}: an entry matches no screenshot of the registry")
        result.append(entry)
    return result


def main():
    registry = json.loads(REGISTRY.read_text(encoding="utf-8"))
    codes = [language["code"] for language in registry["languages"]]
    shots = {shot["id"]: shot for shot in registry["shots"]}

    asked = items("IN_LANGUAGES")
    if asked == ["all"]:
        asked = codes
    if not asked or any(code not in codes for code in asked):
        fail("IN_LANGUAGES: use language codes of the registry (" + ",".join(codes) + ") or all")
    languages = [code for code in codes if code in asked]
    themes = [theme for theme in THEMES if theme in items("IN_THEMES")]
    if not themes or len(themes) != len(set(items("IN_THEMES"))):
        fail("IN_THEMES: use light, dark or both")
    selection = next((s for s in SELECTIONS if s == os.environ.get("IN_SELECTION", "")), None)
    target = next((t for t in TARGETS if t == os.environ.get("IN_TARGET", "")), None)
    if selection is None:
        fail("IN_SELECTION: use " + " or ".join(SELECTIONS))
    if target is None:
        fail("IN_TARGET: use " + " or ".join(TARGETS))

    include = filters("IN_IDS", shots, groups=False)
    exclude = filters("IN_EXCLUDE", shots, groups=True)
    selected = [shot_id for shot_id in shots
                if (not include or any(matches(e, shot_id) for e in include)) and not any(matches(e, shot_id) for e in exclude)]
    if not selected:
        fail("no screenshot is left after IN_IDS and IN_EXCLUDE")
    # A pair (language, theme) gets a job only when one of the selected screenshots has that variant (light-only screenshots, for example).
    pairs = [{"lang": lang, "theme": theme} for lang in languages for theme in themes
             if any(f"{lang}.{theme}" in shots[shot_id]["variants"] for shot_id in selected)]
    if not pairs:
        fail("the selected screenshots have no variant in these languages and themes")
    seed = any(shots[shot_id].get("step") in NEEDS_MODELS for shot_id in selected)
    variants = sum(1 for shot_id in selected for pair in pairs if f"{pair['lang']}.{pair['theme']}" in shots[shot_id]["variants"])

    print(f"matrix={json.dumps({'include': pairs}, separators=(',', ':'))}")
    print(f"ids={','.join(selected)}")
    print(f"selection={selection}")
    print(f"target={target}")
    print(f"seed={'true' if seed else 'false'}")
    print(f"count={variants}")
    print(f"{len(selected)} of {len(shots)} screenshots ({len(shots) - len(selected)} excluded), {len(pairs)} jobs "
          f"({','.join(languages)} x {','.join(themes)}), at most {variants} variants, selection {selection}, target {target}, "
          f"models step seed {'yes' if seed else 'no'}", file=sys.stderr)


if __name__ == "__main__":
    main()
