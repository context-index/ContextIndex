#!/usr/bin/env python3
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Runs one part of a test project, so a slow runner can run a large suite as parallel CI jobs.

    test-part.py <test project folder> <part> <parts> [--print]

The test classes are listed with `dotnet test --list-tests` (the project must be built), counted by their tests and dealt out largest
first to the part with the fewest tests so far: the parts are about equal, every class is in exactly one part, and the same set of tests
gives the same parts. The part runs through scripts/ci/test-retry-failed.sh (one retry of a few failed tests). --print only lists the
classes of the part.
"""
import collections
import pathlib
import subprocess
import sys


def classes(project):
    listed = subprocess.run(["dotnet", "test", "--project", project, "-c", "Release", "--no-build", "--list-tests"],
                            capture_output=True, text=True, encoding="utf-8", errors="replace")
    if listed.returncode != 0:
        sys.exit(f"listing the tests of {project} failed ({listed.returncode}):\n{listed.stdout}{listed.stderr}")
    counts = collections.Counter()
    for line in listed.stdout.splitlines():
        # "  Namespace.Class.Method(arguments)": the arguments may contain dots.
        name = line.strip().split("(", 1)[0]
        if line.startswith("  ") and "." in name and " " not in name:
            counts[name.rsplit(".", 1)[0]] += 1
    if not counts:
        sys.exit(f"no tests listed for {project}")
    return counts


def split(counts, parts):
    load, members = [0] * parts, [[] for _ in range(parts)]
    for name, tests in sorted(counts.items(), key=lambda item: (-item[1], item[0])):
        smallest = load.index(min(load))
        load[smallest] += tests
        members[smallest].append(name)
    return load, members


def main(args):
    project, part, parts = args[0], int(args[1]), int(args[2])
    if not 1 <= part <= parts:
        sys.exit(f"part {part} is not between 1 and {parts}")
    load, members = split(classes(project), parts)
    mine = sorted(members[part - 1])
    print(f"part {part} of {parts}: {len(mine)} classes, {load[part - 1]} of {sum(load)} tests", file=sys.stderr, flush=True)
    if "--print" in args[3:]:
        print("\n".join(mine))
        return 0
    filters = [arg for name in mine for arg in ("--filter-class", name)]
    retry = pathlib.Path(__file__).with_name("test-retry-failed.sh")
    return subprocess.run(["bash", str(retry), project, *filters]).returncode


if __name__ == "__main__":
    # Self-check of the split: every class in exactly one part, parts within one class of each other.
    _load, _members = split(collections.Counter({"a": 5, "b": 4, "c": 3, "d": 3, "e": 1}), 3)
    assert sorted(sum(_members, [])) == ["a", "b", "c", "d", "e"] and max(_load) - min(_load) <= 5, (_load, _members)
    sys.exit(main(sys.argv[1:]))
