#!/bin/bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Package preinstall (scripts/release/package-pkg.sh; runs as root before the payload is written). On an upgrade the installed version
# removes its launchd service with its own CLI, then its files are deleted, so that no file of the old version stays next to the new
# one (Installer only overwrites). The data directory is outside the install folder and is never touched.
set -eu
PREFIX=/usr/local/contextindex
if [ -x "$PREFIX/cli/contextindex" ]; then
  # A version without launchd support registered no service; postinstall fails visibly if an old service is still registered.
  "$PREFIX/cli/contextindex" service uninstall || echo "warning: 'contextindex service uninstall' of the installed version failed"
fi
rm -rf "$PREFIX"
