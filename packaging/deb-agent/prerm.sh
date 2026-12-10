#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# prerm of the contextindex-agent .deb (scripts/release/package-agent-deb.sh): on removal (apt remove/purge, not on upgrade) stops the
# running instances of the user unit and disables it for every user. The users' data (enrollment, device token, state and logs in their
# home folders) is never touched; the devices stay enrolled on the server until they are revoked in the dashboard or with
# "contextindex-agent logout" before the removal.
set -e

UNIT=contextindex-agent.service

case "$1" in
  remove)
    if [ -d /run/systemd/system ]; then
      for user in $(loginctl list-users --no-legend 2>/dev/null | awk '$1 >= 1000 { print $2 }' || true); do
        systemctl --user -M "$user@" stop "$UNIT" 2>/dev/null || true
      done
    fi
    # Only an enabled unit is re-enabled by the next installation; an administrator's "systemctl --global disable" is kept.
    if systemctl --global is-enabled "$UNIT" >/dev/null 2>&1; then
      mkdir -p /var/lib/contextindex-agent && touch /var/lib/contextindex-agent/enable-on-install
    fi
    systemctl --global disable "$UNIT" >/dev/null 2>&1 || true
    ;;
esac

exit 0
