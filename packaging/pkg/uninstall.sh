#!/bin/bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Removes ContextIndex installed by the macOS package (macOS packages have no uninstaller; scripts/release/package-pkg.sh puts this
# script into the install folder): the launchd service, /usr/local/contextindex, the link /usr/local/bin/contextindex and the package
# receipt. The data directory is kept: it is outside the install folder, and "service uninstall" keeps it.
# Usage: sudo /usr/local/contextindex/uninstall.sh
set -eu
PREFIX=/usr/local/contextindex
LINK=/usr/local/bin/contextindex
if [ "$(id -u)" != 0 ]; then echo "error: run it as root: sudo $0" >&2; exit 1; fi
if [ -x "$PREFIX/cli/contextindex" ]; then "$PREFIX/cli/contextindex" service uninstall; fi
if [ "$(readlink "$LINK" 2>/dev/null)" = "$PREFIX/cli/contextindex" ]; then rm -f "$LINK"; fi
rm -rf "$PREFIX"
pkgutil --forget ch.contextindex.contextindex >/dev/null 2>&1 || true
echo "ContextIndex was removed. Its data directory was kept."
