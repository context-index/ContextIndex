#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# postinst of the contextindex-agent .deb (scripts/release/package-agent-deb.sh). The agent is a systemd user unit, one instance per
# signed-in user (/usr/lib/systemd/user/contextindex-agent.service):
#   first installation (also after "apt remove"): enables it for every user (systemctl --global enable), so it starts at each user's next
#     sign-in, and starts it at once for the users signed in now;
#   upgrade: restarts the running instances on the new executable; an administrator's "systemctl --global disable" is kept.
# Never fails the installation (no systemd, for example in an image build): the message says what to do instead. Never touches the
# users' data (enrollment, device token, state and logs in their home folders) or /etc/contextindex-agent/agent.json.
set -e

UNIT=contextindex-agent.service
# Written by prerm on "remove": the next installation enables the unit again.
REENABLE=/var/lib/contextindex-agent/enable-on-install

# The users with a running systemd user manager (UID 1000 and above: no system accounts).
signed_in_users() {
  [ -d /run/systemd/system ] || return 0
  loginctl list-users --no-legend 2>/dev/null | awk '$1 >= 1000 { print $2 }' || true
}

case "$1" in
  configure)
    if [ -z "$2" ] || [ -e "$REENABLE" ]; then
      systemctl --global enable "$UNIT" \
        || echo "contextindex-agent: the user unit was not enabled; enable it later with: sudo systemctl --global enable $UNIT" >&2
      rm -f "$REENABLE"; rmdir /var/lib/contextindex-agent 2>/dev/null || true
      for user in $(signed_in_users); do
        systemctl --user -M "$user@" daemon-reload 2>/dev/null || true
        systemctl --user -M "$user@" start "$UNIT" 2>/dev/null || true
      done
    else
      for user in $(signed_in_users); do
        systemctl --user -M "$user@" daemon-reload 2>/dev/null || true
        systemctl --user -M "$user@" try-restart "$UNIT" 2>/dev/null || true
      done
    fi
    ;;
esac

exit 0
