#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# postrm of the contextindex-agent .deb (scripts/release/package-agent-deb.sh): "apt purge" also deletes the package's own state
# (/var/lib/contextindex-agent) and the machine configuration (dpkg deletes the conffile /etc/contextindex-agent/agent.json; a file
# "configure --scope machine" wrote next to it goes too). The users' data in their home folders is never touched.
set -e

case "$1" in
  purge)
    rm -rf /var/lib/contextindex-agent
    rm -f /etc/contextindex-agent/agent.json /etc/contextindex-agent/agent.json.tmp
    rmdir /etc/contextindex-agent 2>/dev/null || true
    ;;
esac

exit 0
