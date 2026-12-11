#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Builds the client agent's macOS installer package contextindex-agent-<version>-<rid>.pkg from the agent's osx-arm64 or osx-x64 release
# archive (scripts/release/build-agent-artifact.sh; the platform comes from the archive's top-level folder, the package's host architecture is arm64
# or x86_64):
#   /usr/local/contextindex-agent  the archive's contents, unchanged (contextindex-agent with its ad-hoc code signature, README.md,
#                                  LICENSE.md, THIRD-PARTY-NOTICES.md, VERSION), plus install-source ("pkg"), uninstall.sh and
#                                  launchd/local.contextindex.agent.plist (packaging/pkg-agent)
#   preinstall                     an upgrade: stops the signed-in users' agents and removes the installed version's files
#   postinstall                    links /usr/local/bin/contextindex-agent, imports contextindex-agent.json found next to the package,
#                                  installs the LaunchAgent and starts it for the signed-in users
# Uninstall: sudo /usr/local/contextindex-agent/uninstall.sh. Package identifier: ch.contextindex.agent.
# Not signed with a Developer ID (owner decision 2026-12-10): the executable is signed ad hoc, the package is unsigned; MDM and
# "sudo installer -pkg" install it without a Gatekeeper prompt, a package opened from a browser download needs right-click > Open.
# macOS only (pkgbuild, productbuild). Usage: scripts/release/package-agent-pkg.sh <version> <contextindex-agent archive> <output-dir>
set -euo pipefail
VERSION=${1:?version}; ARCHIVE=${2:?archive}; OUT=${3:?output directory}
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
SRC=$ROOT/packaging/pkg-agent
ID=ch.contextindex.agent
# The platform comes from the archive's top-level folder (also for a repacked archive with another file name).
TOP=$(tar -tzf "$ARCHIVE" | awk 'NR == 1'); TOP=${TOP%%/*}  # awk reads the whole list: no SIGPIPE under pipefail
case "$TOP" in
  *-osx-arm64) RID=osx-arm64; HOST_ARCH=arm64 ;;
  *-osx-x64) RID=osx-x64; HOST_ARCH=x86_64 ;;
  *) echo "error: $ARCHIVE is not an osx-arm64 or osx-x64 client agent archive (contextindex-agent-<version>-<rid>/)" >&2; exit 1 ;;
esac
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)
WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/root" "$WORK/scripts" "$WORK/packages"
# The archive has one top-level folder (contextindex-agent-<version>-<rid>/); its contents become the install folder.
tar -xzf "$ARCHIVE" -C "$WORK/root" --strip-components 1
[ -f "$WORK/root/VERSION" ] && [ -x "$WORK/root/contextindex-agent" ] || { echo "error: $ARCHIVE is not a $RID client agent archive" >&2; exit 1; }
ARCHIVE_VERSION=$(tr -d '\r\n' < "$WORK/root/VERSION")
[ "$ARCHIVE_VERSION" = "$VERSION" ] || { echo "error: the archive is version '$ARCHIVE_VERSION', not $VERSION" >&2; exit 1; }
echo pkg > "$WORK/root/install-source"
install -m 0755 "$SRC/uninstall.sh" "$WORK/root/uninstall.sh"
mkdir -p "$WORK/root/launchd"
install -m 0644 "$SRC/local.contextindex.agent.plist" "$WORK/root/launchd/local.contextindex.agent.plist"
plutil -lint "$WORK/root/launchd/local.contextindex.agent.plist"
install -m 0755 "$SRC/scripts/common.sh" "$WORK/scripts/common.sh"
install -m 0755 "$SRC/scripts/preinstall.sh" "$WORK/scripts/preinstall"
install -m 0755 "$SRC/scripts/postinstall.sh" "$WORK/scripts/postinstall"
pkgbuild --root "$WORK/root" --install-location /usr/local/contextindex-agent --scripts "$WORK/scripts" \
  --identifier "$ID" --version "$VERSION" --ownership recommended "$WORK/packages/contextindex-agent.pkg"
sed -e "s/@VERSION@/$VERSION/g" -e "s/@HOST_ARCH@/$HOST_ARCH/g" "$SRC/distribution.xml" > "$WORK/distribution.xml"
PKG="$OUT/contextindex-agent-$VERSION-$RID.pkg"
productbuild --distribution "$WORK/distribution.xml" --package-path "$WORK/packages" "$PKG"
echo "pkg=$PKG"
