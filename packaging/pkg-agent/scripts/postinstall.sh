#!/bin/bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# postinstall of the client agent's macOS package (scripts/release/package-agent-pkg.sh; runs as root after the payload is in
# /usr/local/contextindex-agent). Output goes to /var/log/install.log.
#   1. Puts the command on the PATH: /usr/local/bin/contextindex-agent.
#   2. Settings file: when contextindex-agent.json lies next to the package (the folder of $PACKAGE_PATH), its settings become the
#      machine configuration ("configure --scope machine --import"). An "enrollmentCode" in it is not stored anywhere: it connects the
#      computer for the user signed in at the screen (the code is bound to that user's account and works once), passed on standard input.
#   3. LaunchAgent: /Library/LaunchAgents/local.contextindex.agent.plist starts the agent in every user's session at sign-in; it is loaded
#      at once for the users signed in now.
# Problems with the settings file or the enrollment are reported but do not fail the installation: the agent is installed and each
# user can still run "contextindex-agent enroll". Every user's data (enrollment, device token, state, logs) is never touched.
set -eu
. "$(dirname "$0")/common.sh"
SETTINGS_NAME=contextindex-agent.json

mkdir -p /usr/local/bin
ln -sfn "$AGENT" "$LINK"

package=${PACKAGE_PATH:-${1:-}}
code=""
if [ -n "$package" ] && [ -f "$(dirname "$package")/$SETTINGS_NAME" ]; then
  settings="$(dirname "$package")/$SETTINGS_NAME"
  echo "contextindex-agent: importing the settings of $settings"
  work=$(mktemp -d /tmp/contextindex-agent.XXXXXX) # 0700, root only: it may hold the enrollment code until it is used
  trap 'rm -rf "$work"' EXIT
  cp "$settings" "$work/settings.json"
  # plutil reads and writes JSON; the code is taken out before the import (it is no setting and is never written to a file).
  if code=$(plutil -extract enrollmentCode raw -o - "$work/settings.json" 2>/dev/null); then
    plutil -remove enrollmentCode "$work/settings.json" && plutil -convert json "$work/settings.json"
  else
    code=""
  fi
  "$AGENT" configure --scope machine --import "$work/settings.json" \
    || echo "contextindex-agent: warning: the settings of $settings were not imported (see above)" >&2
fi

console_user=$(stat -f %Su /dev/console 2>/dev/null || true)
console_uid=$(id -u "$console_user" 2>/dev/null || echo 0)
if [ -n "$code" ]; then
  if [ "$console_uid" -ge 500 ]; then
    echo "contextindex-agent: connecting this computer for $console_user"
    printf '%s\n' "$code" | launchctl asuser "$console_uid" sudo -u "$console_user" -H "$AGENT" enroll \
      || echo "contextindex-agent: warning: the enrollment for $console_user failed (see above); connect later with: contextindex-agent enroll" >&2
  else
    echo "contextindex-agent: warning: nobody is signed in at the screen, so the enrollment code was not used; connect later with: contextindex-agent enroll" >&2
  fi
  code=""
fi

install -m 0644 -o root -g wheel "$PREFIX/launchd/$LABEL.plist" "$PLIST"
for uid in $(gui_users); do
  launchctl bootout "gui/$uid/$LABEL" 2>/dev/null || true
  launchctl bootstrap "gui/$uid" "$PLIST" || echo "contextindex-agent: warning: the agent was not started for user $uid; it starts at the next sign-in" >&2
done
