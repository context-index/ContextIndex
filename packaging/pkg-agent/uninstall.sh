#!/bin/bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Removes the client agent installed by its macOS package (macOS packages have no uninstaller; scripts/release/package-agent-pkg.sh puts
# this script into the install folder): stops the agent of every signed-in user, removes the LaunchAgent, /usr/local/contextindex-agent,
# the link /usr/local/bin/contextindex-agent and the package receipt. The machine configuration is kept unless
# --remove-machine-configuration is given. Every user's data (enrollment, device token, state and logs in the home folders) is never
# touched, and the devices stay enrolled on the server: run "contextindex-agent logout" as each user first, or revoke the devices in the
# dashboard.
# Usage: sudo /usr/local/contextindex-agent/uninstall.sh [--remove-machine-configuration]
set -eu
PREFIX=/usr/local/contextindex-agent
LINK=/usr/local/bin/contextindex-agent
LABEL=local.contextindex.agent
MACHINE_CONFIG="/Library/Application Support/ContextIndex Agent"
remove_config=false
case "${1:-}" in
  "") ;;
  --remove-machine-configuration) remove_config=true ;;
  *) echo "usage: sudo $0 [--remove-machine-configuration]" >&2; exit 2 ;;
esac
if [ "$(id -u)" != 0 ]; then echo "error: run it as root: sudo $0" >&2; exit 1; fi
for uid in $(ps -axo uid=,comm= | awk '$2 ~ /(^|\/)loginwindow$/ && $1 >= 500 { print $1 }' | sort -u); do
  launchctl bootout "gui/$uid/$LABEL" 2>/dev/null || true
done
rm -f "/Library/LaunchAgents/$LABEL.plist"
if [ "$(readlink "$LINK" 2>/dev/null)" = "$PREFIX/contextindex-agent" ]; then rm -f "$LINK"; fi
rm -rf "$PREFIX"
pkgutil --forget ch.contextindex.agent >/dev/null 2>&1 || true
if [ "$remove_config" = true ]; then rm -rf "$MACHINE_CONFIG"; fi
echo "The ContextIndex client agent was removed. Every user's data was kept$([ "$remove_config" = true ] || echo ", and so was the machine configuration")."
