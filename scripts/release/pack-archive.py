# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Pack a staged release directory, including Unix executable modes when cross-building on Windows."""
import argparse
from pathlib import Path
import shutil
import tarfile
import tempfile


def unix_metadata(info):
    info.uid = info.gid = 0
    info.uname = info.gname = ""
    # NTFS does not carry the Unix executable bits of the apphosts or the .NET dump collector.
    if info.isdir() or info.isfile():
        info.mode &= ~0o022
    relative = info.name.partition("/")[2]
    if info.isfile() and relative in {"web/ContextIndex.Web", "cli/contextindex", "web/createdump", "cli/createdump", "contextindex-agent"}:
        info.mode |= 0o111
    return info


def pack(stage, output):
    # Replace an earlier archive only after its replacement closes successfully.
    with tempfile.TemporaryDirectory(dir=output.parent) as scratch:
        target = Path(scratch) / output.name
        if output.name.endswith(".tar.gz"):
            with tarfile.open(target, "w:gz", compresslevel=6) as archive:
                archive.add(stage, arcname=stage.name, filter=unix_metadata)
        elif output.suffix == ".zip":
            shutil.make_archive(str(target.with_suffix("")), "zip", root_dir=stage.parent, base_dir=stage.name)
        else:
            raise ValueError(f"Unsupported archive format: {output.name}")
        target.replace(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    pack(args.stage.resolve(), args.output.resolve())
