#!/bin/bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Shared by preinstall and postinstall of the client agent's macOS package (sourced; scripts/release/package-agent-pkg.sh).
PREFIX=/usr/local/contextindex-agent
AGENT=$PREFIX/contextindex-agent
LINK=/usr/local/bin/contextindex-agent
LABEL=local.contextindex.agent
PLIST=/Library/LaunchAgents/$LABEL.plist

# The user ids with a graphical session now (one loginwindow process each; fast user switching gives several).
gui_users() {
  ps -axo uid=,comm= | awk '$2 ~ /(^|\/)loginwindow$/ && $1 >= 500 { print $1 }' | sort -u
}

# Unloads the agent of every signed-in user (it stops; launchd does not restart it).
unload_agents() {
  local uid
  for uid in $(gui_users); do
    launchctl bootout "gui/$uid/$LABEL" 2>/dev/null || true
  done
}
