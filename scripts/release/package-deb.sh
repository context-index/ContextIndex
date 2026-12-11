#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Builds the Debian/Ubuntu package contextindex-<version>-<rid>.deb (the release asset name, no "~") from a self-contained linux-x64 or linux-arm64 release archive
# (scripts/release/build-artifact.sh), with dpkg-deb only (no debhelper). Needs: tar, gzip, dpkg-deb, readelf (binutils).
#   /opt/contextindex/            the archive's contents, unchanged (web/, cli/, contrib/, benchmark/, VERSION, LICENSE.md, ...)
#   /opt/contextindex/install-source   "deb": how this installation was installed (next to VERSION)
#   /usr/bin/contextindex         symbolic link to /opt/contextindex/cli/contextindex
#   maintainer scripts            packaging/deb/postinst.sh and prerm.sh: "contextindex service install" on the first installation,
#                                 restart on upgrade, "contextindex service uninstall" on removal; /var/lib/contextindex is never deleted
# Version: X.Y.Z stays X.Y.Z, X.Y.Z-PRE becomes X.Y.Z~PRE ("~" sorts before everything, so 0.9.0~beta.1 < 0.9.0~rc.1 < 0.9.0).
# Unsigned: there is no APT repository yet; users verify the file with SHA256SUMS.txt of the release.
# Usage: scripts/release/package-deb.sh <version> <linux-x64|linux-arm64> <archive.tar.gz> <output-dir>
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
PKG=$WORK/pkg; APP=$PKG/opt/contextindex; DOC=$PKG/usr/share/doc/contextindex
mkdir -p "$APP" "$PKG/usr/bin" "$DOC" "$PKG/usr/share/lintian/overrides" "$PKG/DEBIAN"
tar -xzf "$ARCHIVE" -C "$APP" --strip-components=1 --no-same-owner
for file in web/ContextIndex.Web cli/contextindex VERSION; do
  [ -f "$APP/$file" ] || { echo "error: the archive misses $file" >&2; exit 1; }
done
ARCHIVE_VERSION=$(tr -d '\r\n' < "$APP/VERSION")
[ "$ARCHIVE_VERSION" = "$VERSION" ] || { echo "error: the archive is version '$ARCHIVE_VERSION', not $VERSION" >&2; exit 1; }
echo deb > "$APP/install-source"
# The archive gives every file mode 0744: directories, ELF programs and scripts 0755, everything else 0644 (shared libraries are
# loaded, not run: lintian shared-library-is-executable, executable-not-elf-or-script).
find "$PKG" -type d -exec chmod 0755 {} +
find "$PKG" -type f -exec chmod 0644 {} +
find "$APP" -type f ! -name '*.so*' -exec sh -c 'for f; do case $(head -c 4 "$f" | tr -d "\0") in "$(printf "\177ELF")"|"#!"*) chmod 0755 "$f" ;; esac; done' sh {} +
ln -s /opt/contextindex/cli/contextindex "$PKG/usr/bin/contextindex"

# The newest glibc symbol version the binaries need (readelf reads every architecture's ELF files). readelf fails on the executable
# scripts (not ELF), so the pipeline status is ignored here (set -e would end the script silently); the check below catches no result.
# Not counted: the llama.cpp libraries of the local chat models (libggml*, libllama*, libmtmd*; on linux-arm64 they need glibc 2.38).
# On an older glibc only the local chat models fail to load; everything else works (documented).
GLIBC=$(set +o pipefail; find "$APP" -type f \( -name '*.so*' -o -perm -u+x \) ! -name 'libggml*' ! -name 'libllama*' ! -name 'libmtmd*' \
  -exec readelf -V --wide {} + 2>/dev/null | grep -o 'Name: GLIBC_[0-9.]*' | sed 's/.*GLIBC_//' | sort -uV | tail -n 1)
[ -n "$GLIBC" ] || { echo "error: no glibc version found in the binaries" >&2; exit 1; }
# .NET loads ICU and OpenSSL at run time (dlopen, any version): one alternative per version the supported distributions ship.
ICU=$(for v in $(seq 80 -1 66); do printf 'libicu%s | ' "$v"; done); ICU=${ICU% | }
# libgomp1: OpenMP, needed by the CPU backends of the local chat models (llama.cpp).
DEPENDS="libc6 (>= $GLIBC), libgcc-s1 | libgcc1, libstdc++6, libgomp1, $ICU, libssl3t64 | libssl3 | libssl1.1, tzdata, ca-certificates"
# Vulkan: GPU backend of the local chat models (the CPU backend works without it); GSSAPI: Kerberos/Negotiate authentication.
RECOMMENDS="libvulkan1, libgssapi-krb5-2"

cat > "$PKG/DEBIAN/control" <<EOF
Package: contextindex
Version: $DEBVERSION
Architecture: $ARCH
Maintainer: $MAINTAINER
Installed-Size: $(du -sk --exclude=DEBIAN "$PKG" | cut -f1)
Depends: $DEPENDS
Recommends: $RECOMMENDS
Section: devel
Priority: optional
Homepage: https://github.com/context-index/ContextIndex
Description: offline-first knowledge engine for developers and AI coding agents
 ContextIndex indexes code, documentation and configuration from read-only
 folders and Git repositories, and answers through a web UI, an HTTP API, a
 command-line tool and the Model Context Protocol (MCP).
 .
 This package installs the self-contained release into /opt/contextindex,
 the command-line tool as /usr/bin/contextindex and the web host as the
 systemd service contextindex.service (user contextindex, data directory
 /var/lib/contextindex, http://127.0.0.1:5184). Removing the package keeps
 the data directory.
EOF
install -m 0755 "$ROOT/packaging/deb/postinst.sh" "$PKG/DEBIAN/postinst"
install -m 0755 "$ROOT/packaging/deb/prerm.sh" "$PKG/DEBIAN/prerm"

YEAR=$(date -u -d "@${SOURCE_DATE_EPOCH:-$(date +%s)}" +%Y)
cat > "$DOC/copyright" <<EOF
Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
Upstream-Name: ContextIndex
Source: https://github.com/context-index/ContextIndex

Files: *
Copyright: 2026$([ "$YEAR" -gt 2026 ] && echo "-$YEAR") Husam Ebish
License: LicenseRef-ContextIndex-SAL-1.1
 ContextIndex Source Available License (CISAL) 1.1, the full text is in
 /opt/contextindex/LICENSE.md. The licences of the bundled third-party
 components are listed in /opt/contextindex/THIRD-PARTY-NOTICES.md.
EOF
{
  echo "contextindex ($DEBVERSION) unstable; urgency=medium"
  echo
  echo "  * ContextIndex $VERSION. Release notes: /opt/contextindex/CHANGELOG.md"
  echo
  echo " -- $MAINTAINER  $(date -u -R -d "@${SOURCE_DATE_EPOCH:-$(date +%s)}")"
} | gzip -9n > "$DOC/changelog.gz"
chmod 0644 "$DOC/copyright" "$DOC/changelog.gz"

cat > "$PKG/usr/share/lintian/overrides/contextindex" <<'EOF'
# Self-contained third-party application: the release archive is installed unchanged under /opt (FHS add-on software).
contextindex: dir-or-file-in-opt *
# Third-party binaries shipped as built upstream; their bundled copies cannot be replaced by the Debian packages.
# ONNX Runtime (libonnxruntime*.so) links curl and mbedtls statically.
contextindex: embedded-library curl *
contextindex: embedded-library mbedtls *
# The .NET runtime's libSystem.IO.Compression.Native.so contains zstd.
contextindex: embedded-library libzstd *
# The NuGet native libraries (SQLite, tree-sitter, llama.cpp) are shipped as published, with their symbols.
contextindex: unstripped-binary-or-object *
EOF
chmod 0644 "$PKG/usr/share/lintian/overrides/contextindex"

DEB="$OUT/contextindex-${VERSION}-${RID}.deb"
dpkg-deb --root-owner-group -Zxz --build "$PKG" "$DEB"
echo "deb=$DEB"
