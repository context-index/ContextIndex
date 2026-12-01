# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""The checkout and download are outside the measured indexing interval."""
import subprocess
from pathlib import Path

# report dataset, public upstream, exact commit, relative source, keyword
CORPORA = {
    "petclinic": ("oss-spring-petclinic", "spring-projects/spring-petclinic",
                  "6b2ad3e46f086bcafdb102314a605e837f582e1e", ".", "veterinarian"),
    "efcore": ("efcore", "dotnet/efcore", "f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c",
               ".", "DbContext"),
    "runtime": ("dotnet-runtime-97851ee8", "dotnet/runtime", "97851ee85878279f8f868e9d79b823873380f632",
                "src/libraries/System.Collections/src/System/Collections/Generic", "PriorityQueue"),
}


def checkout(name, root, mirror=None):
    _, repo, commit, subset, _ = CORPORA[name]
    dest = root / name
    subprocess.run(["git", "init", "--quiet", str(dest)], check=True)
    git = ["git", "-C", str(dest)]
    remote = Path(mirror).resolve().as_uri() if mirror else "https://github.com/" + repo
    subprocess.run(git + ["fetch", "--quiet", "--filter=blob:none", "--depth=1", remote, commit], check=True)
    if subset != ".":
        subprocess.run(git + ["sparse-checkout", "set", subset], check=True)
    subprocess.run(git + ["checkout", "--quiet", "--detach", commit], check=True)
    return dest / subset
