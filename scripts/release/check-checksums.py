# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
"""Checks the checksum file of a release folder (no dependencies; docs/RELEASING.md, docs/VERIFY-DOWNLOAD.md).

The folder holds exactly the files attached to a GitHub release. SHA256SUMS.txt is in the format of `sha256sum` (one line
`<64 lower-case hex>  <file name>` per file, LF line ends, sorted, no duplicates, plain file names) and must list every file of the folder
with its correct SHA-256: no file without a line (an extra asset), no line without a file (a missing asset). The only files not listed
are SHA256SUMS.txt itself and its Sigstore bundle SHA256SUMS.txt.sigstore.json (made after it).

Options:
  --signed             the Sigstore bundle must be present (and look like a Sigstore bundle; cosign verifies it cryptographically)
  --version <version>  the folder must hold exactly the assets of that release: the archives of every platform,
                       the client agent archives (contextindex-agent-<version>-<rid>), the CLI and client agent tool packages,
                       the Docker start archive (contextindex-<version>-docker.zip), the installer packages (server and client agent)
                       and one SPDX SBOM per archive and tool package
Usage: python3 scripts/release/check-checksums.py <directory> [--signed] [--version <version>]"""
import argparse
import hashlib
import json
import pathlib
import re
import sys

SUMS = "SHA256SUMS.txt"
BUNDLE = SUMS + ".sigstore.json"
LINE = re.compile(r"([0-9a-f]{64})  ([A-Za-z0-9][A-Za-z0-9._+-]*)")
# The platforms of the server's release archives and CLI tool packages (the matrix of the archives job in .github/workflows/release.yml;
# check-cli-tool-packages.py).
RIDS = ["win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-arm64"]
# The client agent's platforms: the server's plus Intel Macs (osx-x64: the agent only, ONNX Runtime has no Intel Mac build after 1.23.2).
AGENT_RIDS = RIDS + ["osx-x64"]
# The installer packages (the installers job): built from the archive of their platform, so its SBOM covers them.
PACKAGES = [("win-x64", "msi"), ("win-arm64", "msi"), ("osx-arm64", "pkg"), ("linux-x64", "deb"), ("linux-arm64", "deb"), ("linux-x64", "rpm"), ("linux-arm64", "rpm")]
# The client agent's packages (the installers job, scripts/release/package-agent-<kind>.sh and package-agent-msi.ps1), built from the agent
# archive of their platform.
AGENT_PACKAGES = [("win-x64", "msi"), ("win-arm64", "msi"), ("osx-arm64", "pkg"), ("osx-x64", "pkg"), ("linux-x64", "deb"), ("linux-arm64", "deb"), ("linux-x64", "rpm"), ("linux-arm64", "rpm")]


def expected_assets(version):
    """The release assets of a version (docs/RELEASING.md, "Artifacts and verification"), without the checksum file and its bundle."""
    built = [f"contextindex-{version}-{rid}.{'zip' if rid.startswith('win') else 'tar.gz'}" for rid in RIDS]
    # The client agent (scripts/release/build-agent-artifact.sh, built by the archives job); /account/agent links to these names.
    built += [f"contextindex-agent-{version}-{rid}.{'zip' if rid.startswith('win') else 'tar.gz'}" for rid in AGENT_RIDS]
    # The start files with the Compose files (scripts/release/build-docker-bundle.sh), for every platform with Docker.
    built += [f"contextindex-{version}-docker.zip"]
    # The .NET tool packages of the CLI and of the client agent: a pointer package plus one package per platform.
    for tool, rids in (("ContextIndex.Cli", RIDS), ("ContextIndex.Agent", AGENT_RIDS)):
        built += [f"{tool}.{version}.nupkg"]
        built += [f"{tool}.{rid}.{version}.nupkg" for rid in rids]
    packages = {f"contextindex-{version}-{rid}.{kind}" for rid, kind in PACKAGES}
    # The client agent's packages, the Windows Installer packages (scripts/release/package-agent-msi.ps1) included.
    packages |= {f"contextindex-agent-{version}-{rid}.{kind}" for rid, kind in AGENT_PACKAGES}
    return set(built) | {name + ".spdx.json" for name in built} | packages


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def check(folder, signed, version):
    errors = []
    sums_path = folder / SUMS
    if not sums_path.is_file():
        return [f"{SUMS} is missing"]
    raw = sums_path.read_bytes()
    if b"\r" in raw:
        errors.append(f"{SUMS} has CR line ends (sha256sum format: LF only)")
    if not raw.endswith(b"\n"):
        errors.append(f"{SUMS} does not end with a line feed")
    listed = {}
    names = []
    for number, line in enumerate(raw.decode("utf-8", errors="replace").replace("\r", "").split("\n")[:-1], 1):
        match = LINE.fullmatch(line)
        if not match:
            errors.append(f"{SUMS}:{number}: not '<sha256>  <file name>': {line!r}")
            continue
        digest, name = match.groups()
        if name in listed:
            errors.append(f"{SUMS}:{number}: {name} is listed twice")
        if name in (SUMS, BUNDLE):
            errors.append(f"{SUMS}:{number}: {name} cannot be listed in {SUMS}")
        listed[name] = digest
        names.append(name)
    if names != sorted(names):
        errors.append(f"{SUMS} is not sorted by file name")
    if not listed:
        errors.append(f"{SUMS} lists no files")
    present = {p.name for p in folder.iterdir()}
    for path in sorted(folder.iterdir()):
        if not path.is_file():
            errors.append(f"{path.name} is not a regular file")
    for name in sorted(present - set(listed) - {SUMS, BUNDLE}):
        errors.append(f"{name} is not listed in {SUMS}")
    for name in sorted(set(listed) - present):
        errors.append(f"{name} is listed in {SUMS} but missing")
    for name in sorted(set(listed) & present):
        if (folder / name).is_file() and sha256(folder / name) != listed[name]:
            errors.append(f"{name} does not match its SHA-256 in {SUMS}")
    if signed:
        bundle = folder / BUNDLE
        if not bundle.is_file():
            errors.append(f"{BUNDLE} (the Sigstore signature of {SUMS}) is missing")
        else:
            try:
                media_type = json.loads(bundle.read_text(encoding="utf-8")).get("mediaType", "")
            except (ValueError, AttributeError):
                media_type = ""
            if not str(media_type).startswith("application/vnd.dev.sigstore.bundle"):
                errors.append(f"{BUNDLE} is not a Sigstore bundle")
    if version is not None:
        expected = expected_assets(version)
        for name in sorted(expected - set(listed)):
            errors.append(f"the release asset {name} is missing")
        for name in sorted(set(listed) - expected):
            errors.append(f"{name} is not an asset of release {version}")
    return errors


def main():
    parser = argparse.ArgumentParser(description="Checks SHA256SUMS.txt of a release folder.")
    parser.add_argument("directory")
    parser.add_argument("--signed", action="store_true", help="the Sigstore bundle SHA256SUMS.txt.sigstore.json must be present")
    parser.add_argument("--version", help="the folder must hold exactly the assets of this release version")
    args = parser.parse_args()
    folder = pathlib.Path(args.directory)
    if not folder.is_dir():
        print(f"ERROR: {folder} is not a directory")
        return 1
    errors = check(folder, args.signed, args.version)
    for error in errors:
        print("ERROR:", error)
    if errors:
        return 1
    count = sum(1 for line in (folder / SUMS).read_text(encoding="utf-8").splitlines() if line)
    print(f"{SUMS} OK: {count} files listed and matching{', signature bundle present' if args.signed else ''}"
          f"{f', complete release {args.version}' if args.version else ''}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
