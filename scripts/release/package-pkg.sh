#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Builds the macOS installer package contextindex-<version>-<rid>.pkg from the osx-arm64 or osx-x64 release archive (build-artifact.sh;
# the platform comes from the archive's top-level folder; the package's host architecture is arm64 or x86_64).
#   /usr/local/contextindex  the archive's contents, unchanged (web/, cli/, contrib/, VERSION, ...; the ad-hoc code signatures are part
#                            of the Mach-O files and survive), plus install-source ("pkg", next to VERSION) and uninstall.sh
#   preinstall               an upgrade: removes the installed version's launchd service and files (packaging/pkg/scripts)
#   postinstall              links /usr/local/bin/contextindex and runs "contextindex service install" (registered and started)
# Uninstall: sudo /usr/local/contextindex/uninstall.sh (the data directory is kept). Package identifier: ch.contextindex.contextindex.
# Unsigned: there is no Developer ID Installer certificate yet, so Gatekeeper blocks a downloaded package until it is allowed.
# macOS only (pkgbuild, productbuild). Usage: scripts/release/package-pkg.sh <version> <archive> <output-dir>
set -euo pipefail
VERSION=${1:?version}; ARCHIVE=${2:?archive}; OUT=${3:?output directory}
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
SRC=$ROOT/packaging/pkg
ID=ch.contextindex.contextindex
# The platform comes from the archive's top-level folder (also for a repacked archive with another file name).
TOP=$(tar -tzf "$ARCHIVE" | awk 'NR == 1'); TOP=${TOP%%/*}  # awk reads the whole list: no SIGPIPE under pipefail
case "$TOP" in
  *-osx-arm64) RID=osx-arm64; HOST_ARCH=arm64 ;;
  *-osx-x64) RID=osx-x64; HOST_ARCH=x86_64 ;;
  *) echo "error: $ARCHIVE is not an osx-arm64 or osx-x64 release archive (contextindex-<version>-<rid>/)" >&2; exit 1 ;;
esac
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)
WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/root" "$WORK/scripts" "$WORK/packages"
# The archive has one top-level folder (contextindex-<version>-<rid>/); its contents become the install folder.
tar -xzf "$ARCHIVE" -C "$WORK/root" --strip-components 1
[ -f "$WORK/root/VERSION" ] && [ -x "$WORK/root/cli/contextindex" ] || { echo "error: $ARCHIVE is not a $RID release archive" >&2; exit 1; }
echo pkg > "$WORK/root/install-source"
install -m 0755 "$SRC/uninstall.sh" "$WORK/root/uninstall.sh"
install -m 0755 "$SRC/scripts/preinstall.sh" "$WORK/scripts/preinstall"
install -m 0755 "$SRC/scripts/postinstall.sh" "$WORK/scripts/postinstall"
pkgbuild --root "$WORK/root" --install-location /usr/local/contextindex --scripts "$WORK/scripts" \
  --identifier "$ID" --version "$VERSION" --ownership recommended "$WORK/packages/contextindex.pkg"
sed -e "s/@VERSION@/$VERSION/g" -e "s/@HOST_ARCH@/$HOST_ARCH/g" "$SRC/distribution.xml" > "$WORK/distribution.xml"
PKG="$OUT/contextindex-$VERSION-$RID.pkg"
productbuild --distribution "$WORK/distribution.xml" --package-path "$WORK/packages" "$PKG"
echo "pkg=$PKG"
