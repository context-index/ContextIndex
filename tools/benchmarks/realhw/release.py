# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Download a named release with the read-only gh CLI and verify the archive checksum."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tarfile
import zipfile


def gh(*args):
    return subprocess.check_output(["gh", *args], text=True)


def install(tag, rid, target):
    if not re.fullmatch(r"v[0-9]+[.][0-9]+[.][0-9]+(?:-[0-9A-Za-z.-]+)?", tag):
        raise ValueError("Expected a release version tag starting with v")
    target.mkdir(parents=True, exist_ok=False)
    name = f"contextindex-{tag[1:]}-{rid}"
    archive = target / (name + (".zip" if rid.startswith("win") else ".tar.gz"))
    gh("release", "download", tag, "--pattern", archive.name, "--pattern", "SHA256SUMS.txt", "--dir", str(target))
    checks = (target / "SHA256SUMS.txt").read_text().splitlines()
    expected, = [line.split()[0] for line in checks if line.split()[-1].lstrip("*") == archive.name]
    with archive.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
            raise ValueError("Release archive checksum mismatch")
    if archive.suffix == ".zip":
        with zipfile.ZipFile(archive) as file:
            file.extractall(target)
    else:
        with tarfile.open(archive) as file:
            file.extractall(target, filter="data")
    return target / name


def previous_tag(tag):
    releases = json.loads(gh("api", "--paginate", "--slurp", "repos/{owner}/{repo}/releases?per_page=100"))
    published = [r for page in releases for r in page if not r["draft"]]
    current, = [r for r in published if r["tag_name"] == tag]
    earlier = [r for r in published if r["published_at"] < current["published_at"]]
    if not earlier:
        raise ValueError("No earlier published build. Supply the previous release explicitly.")
    return max(earlier, key=lambda r: r["published_at"])["tag_name"]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("rid", choices=["linux-x64", "linux-arm64", "osx-arm64", "win-x64"])
    parser.add_argument("directory", type=Path)
    parser.add_argument("--tag", required=True)
    parser.add_argument("--previous", action="store_true")
    args = parser.parse_args()
    print(install(previous_tag(args.tag) if args.previous else args.tag, args.rid, args.directory))
