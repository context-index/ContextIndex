#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Builds the RPM package (Fedora, RHEL and rebuilds) from a self-contained linux-x64 or linux-arm64 release archive
# (scripts/release/build-artifact.sh) with packaging/rpm/contextindex.spec: <output-dir>/contextindex-<version>-<rid>.rpm (the release asset name, no "~").
# Usage: scripts/release/package-rpm.sh <version> <rid> <archive.tar.gz> <output-dir>
#   version  X.Y.Z[-pre], the release version. RPM version: X.Y.Z, a pre-release becomes X.Y.Z~pre (0.9.0-beta.1 -> 0.9.0~beta.1,
#            "~" sorts before the release, so 0.9.0~beta.1 < 0.9.0~rc.1 < 0.9.0); a "-" inside the pre-release part becomes ".".
#   rid      linux-x64 (x86_64) or linux-arm64 (aarch64)
# Needs rpmbuild (Debian/Ubuntu: apt-get install rpm). The package is not signed.
set -euo pipefail
VERSION=${1:?version}; RID=${2:?rid}; ARCHIVE=${3:?archive}; OUT=${4:?output directory}
case "$RID" in linux-x64) ARCH=x86_64 ;; linux-arm64) ARCH=aarch64 ;; *) echo "error: unsupported RID $RID (linux-x64 or linux-arm64)" >&2; exit 1 ;; esac
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] || { echo "error: version $VERSION is not X.Y.Z[-pre]" >&2; exit 1; }
RPM_VERSION=$(printf '%s' "$VERSION" | sed 's/-/~/; s/-/./g')
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)
TOP=$(mktemp -d)
trap 'rm -rf "$TOP"' EXIT
mkdir -p "$TOP/stage"
tar -xzf "$ARCHIVE" -C "$TOP/stage" --strip-components=1
for file in web/ContextIndex.Web cli/contextindex VERSION; do
  [ -f "$TOP/stage/$file" ] || { echo "error: $ARCHIVE is not a release archive (no $file)" >&2; exit 1; }
done
ARCHIVE_VERSION=$(cat "$TOP/stage/VERSION")
[ "$ARCHIVE_VERSION" = "$VERSION" ] || echo "warning: the archive reports version $ARCHIVE_VERSION, the package is $VERSION" >&2
rpmbuild -bb --target "$ARCH" --define "_topdir $TOP/rpmbuild" --define "ci_version $RPM_VERSION" --define "ci_stage $TOP/stage" \
  "$ROOT/packaging/rpm/contextindex.spec"
cp "$TOP/rpmbuild/RPMS/$ARCH/contextindex-$RPM_VERSION-1.$ARCH.rpm" "$OUT/contextindex-$VERSION-$RID.rpm"
echo "rpm=$OUT/contextindex-$VERSION-$RID.rpm"
