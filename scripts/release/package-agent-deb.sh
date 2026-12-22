#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Builds the Debian/Ubuntu package of the client agent, contextindex-agent-<version>-<rid>.deb (the release asset name, no "~"), from the
# agent's linux-x64 or linux-arm64 release archive (scripts/release/build-agent-artifact.sh), with dpkg-deb only (no debhelper):
#   /usr/bin/contextindex-agent                        the archive's single-file executable, unchanged
#   /usr/lib/systemd/user/contextindex-agent.service   the user unit (packaging/agent-linux), enabled for every user by postinst
#   /etc/contextindex-agent/agent.json                 the machine configuration, a conffile (upgrades keep the administrator's changes)
#   /etc/xdg/autostart/contextindex-agent-tray.desktop the tray icon on desktops (packaging/agent-linux), a conffile
#   /usr/share/doc/contextindex-agent/                 README.md, THIRD-PARTY-NOTICES.md, copyright, changelog.gz
#   maintainer scripts                                 packaging/deb-agent (postinst, prerm, postrm): the users' data is never touched
# Version: X.Y.Z stays X.Y.Z, X.Y.Z-PRE becomes X.Y.Z~PRE ("~" sorts before everything, so 0.9.0~beta.1 < 0.9.0~rc.1 < 0.9.0).
# Unsigned: there is no APT repository yet; users verify the file with SHA256SUMS.txt of the release.
# Usage: scripts/release/package-agent-deb.sh <version> <linux-x64|linux-arm64> <contextindex-agent archive.tar.gz> <output-dir>
#   CONTEXTINDEX_DEB_MAINTAINER overrides the Maintainer field; SOURCE_DATE_EPOCH fixes the changelog date (reproducible builds).
set -euo pipefail
VERSION=${1:?version}; RID=${2:?rid}; ARCHIVE=${3:?archive}; OUT=${4:?output directory}
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.]+)?$ ]] || { echo "error: version '$VERSION' is not X.Y.Z or X.Y.Z-PRE" >&2; exit 1; }
DEBVERSION=${VERSION/-/\~}
case "$RID" in linux-x64) ARCH=amd64 ;; linux-arm64) ARCH=arm64 ;; *) echo "error: unsupported RID $RID (linux-x64 or linux-arm64)" >&2; exit 1 ;; esac
[ -f "$ARCHIVE" ] || { echo "error: $ARCHIVE not found" >&2; exit 1; }
MAINTAINER=${CONTEXTINDEX_DEB_MAINTAINER:-ContextIndex <info@contextindex.ch>}
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)

WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
STAGE=$WORK/stage; PKG=$WORK/pkg; DOC=$PKG/usr/share/doc/contextindex-agent
mkdir -p "$STAGE" "$PKG/usr/bin" "$PKG/usr/lib/systemd/user" "$PKG/etc/contextindex-agent" "$PKG/etc/xdg/autostart" "$DOC" "$PKG/usr/share/lintian/overrides" "$PKG/DEBIAN"
tar -xzf "$ARCHIVE" -C "$STAGE" --strip-components=1 --no-same-owner
for file in contextindex-agent README.md LICENSE.md THIRD-PARTY-NOTICES.md VERSION; do
  [ -f "$STAGE/$file" ] || { echo "error: $ARCHIVE is not a client agent archive (no $file)" >&2; exit 1; }
done
ARCHIVE_VERSION=$(tr -d '\r\n' < "$STAGE/VERSION")
[ "$ARCHIVE_VERSION" = "$VERSION" ] || { echo "error: the archive is version '$ARCHIVE_VERSION', not $VERSION" >&2; exit 1; }

install -m 0755 "$STAGE/contextindex-agent" "$PKG/usr/bin/contextindex-agent"
install -m 0644 "$ROOT/packaging/agent-linux/contextindex-agent.service" "$PKG/usr/lib/systemd/user/contextindex-agent.service"
install -m 0644 "$ROOT/packaging/agent-linux/agent.json" "$PKG/etc/contextindex-agent/agent.json"
install -m 0644 "$ROOT/packaging/agent-linux/contextindex-agent-tray.desktop" "$PKG/etc/xdg/autostart/contextindex-agent-tray.desktop"
install -m 0644 "$STAGE/README.md" "$STAGE/THIRD-PARTY-NOTICES.md" "$DOC/"
find "$PKG" -type d -exec chmod 0755 {} +

# The newest glibc symbol version the executable needs (the native libraries bundled into the single file are extracted at run time
# and need no newer one). readelf fails on no ELF file, so the pipeline status is ignored; the check below catches no result.
GLIBC=$(set +o pipefail; readelf -V --wide "$PKG/usr/bin/contextindex-agent" 2>/dev/null | grep -o 'Name: GLIBC_[0-9.]*' | sed 's/.*GLIBC_//' | sort -uV | tail -n 1)
[ -n "$GLIBC" ] || { echo "error: no glibc version found in the executable" >&2; exit 1; }
# .NET loads ICU and OpenSSL at run time (dlopen, any version): one alternative per version the supported distributions ship.
ICU=$(for v in $(seq 80 -1 66); do printf 'libicu%s | ' "$v"; done); ICU=${ICU% | }
DEPENDS="libc6 (>= $GLIBC), libgcc-s1 | libgcc1, libstdc++6, $ICU, libssl3t64 | libssl3 | libssl1.1, ca-certificates"

cat > "$PKG/DEBIAN/control" <<EOF
Package: contextindex-agent
Version: $DEBVERSION
Architecture: $ARCH
Maintainer: $MAINTAINER
Installed-Size: $(du -sk --exclude=DEBIAN "$PKG" | cut -f1)
Depends: $DEPENDS
Section: utils
Priority: optional
Homepage: https://github.com/context-index/ContextIndex
Description: ContextIndex client agent: syncs folders to a ContextIndex server
 The client agent runs for each signed-in user and syncs the folders the user
 chooses into personal projects on a ContextIndex server, which indexes them for
 search, the AI chat and MCP. Only the owner can search a personal project.
 .
 This package installs the self-contained executable as
 /usr/bin/contextindex-agent, the systemd user unit contextindex-agent.service
 (enabled for every user) and the machine configuration
 /etc/contextindex-agent/agent.json. Each user connects the computer once with
 "contextindex-agent enroll". Removing the package keeps every user's data.
EOF
printf '%s\n' /etc/contextindex-agent/agent.json /etc/xdg/autostart/contextindex-agent-tray.desktop > "$PKG/DEBIAN/conffiles"
install -m 0755 "$ROOT/packaging/deb-agent/postinst.sh" "$PKG/DEBIAN/postinst"
install -m 0755 "$ROOT/packaging/deb-agent/prerm.sh" "$PKG/DEBIAN/prerm"
install -m 0755 "$ROOT/packaging/deb-agent/postrm.sh" "$PKG/DEBIAN/postrm"
chmod 0644 "$PKG/DEBIAN/control" "$PKG/DEBIAN/conffiles"

YEAR=$(date -u -d "@${SOURCE_DATE_EPOCH:-$(date +%s)}" +%Y)
{
  cat <<EOF
Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
Upstream-Name: ContextIndex
Source: https://github.com/context-index/ContextIndex

Files: *
Copyright: 2026$([ "$YEAR" -gt 2026 ] && echo "-$YEAR") Husam Ebish
License: LicenseRef-CISAL-1.1
 The licences of the bundled third-party components are listed in
 /usr/share/doc/contextindex-agent/THIRD-PARTY-NOTICES.md.
 .
EOF
  # The full licence text, indented as the copyright format requires (an empty line becomes " .").
  sed -e 's/^[[:space:]]*$/./' -e 's/^/ /' "$STAGE/LICENSE.md"
} > "$DOC/copyright"
{
  echo "contextindex-agent ($DEBVERSION) unstable; urgency=medium"
  echo
  echo "  * ContextIndex client agent $VERSION. Release notes: https://github.com/context-index/ContextIndex/releases"
  echo
  echo " -- $MAINTAINER  $(date -u -R -d "@${SOURCE_DATE_EPOCH:-$(date +%s)}")"
} | gzip -9n > "$DOC/changelog.gz"
chmod 0644 "$DOC/copyright" "$DOC/changelog.gz"

cat > "$PKG/usr/share/lintian/overrides/contextindex-agent" <<'EOF'
# A self-contained, trimmed .NET single-file executable: the .NET runtime (with zlib-ng and Brotli in System.IO.Compression.Native) and
# the SQLite library of the state database are bundled into it as published; they cannot be replaced by the Debian packages.
contextindex-agent: embedded-library *
contextindex-agent: unstripped-binary-or-object *
# The command reference is "contextindex-agent --help" and the documentation site; there is no manual page yet.
contextindex-agent: no-manual-page *
EOF
chmod 0644 "$PKG/usr/share/lintian/overrides/contextindex-agent"

DEB="$OUT/contextindex-agent-${VERSION}-${RID}.deb"
dpkg-deb --root-owner-group -Zxz --build "$PKG" "$DEB"
echo "deb=$DEB"
