#!/bin/bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# preinstall of the client agent's macOS package (scripts/release/package-agent-pkg.sh; runs as root before the payload is written). On
# an upgrade the running agents of the signed-in users stop and the installed version's files are deleted, so no file of the old version
# stays next to the new one (Installer only overwrites). The machine configuration (/Library/Application Support/ContextIndex Agent) and
# every user's data (enrollment, device token, state and logs in the home folders) are outside the install folder and never touched.
set -eu
. "$(dirname "$0")/common.sh"
if [ -e "$PREFIX" ]; then
  unload_agents
  rm -rf "$PREFIX"
fi
