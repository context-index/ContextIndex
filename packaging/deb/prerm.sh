#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# prerm of the contextindex .deb (scripts/release/package-deb.sh): on removal (apt remove/purge, not on upgrade) stops, disables and
# deletes contextindex.service ("contextindex service uninstall"). The system user contextindex and the data directory
# /var/lib/contextindex are always kept, also on purge: they hold the database, the keys and the indexes.
set -e

case "$1" in
  remove)
    if [ -f /etc/systemd/system/contextindex.service ]; then
      # A failure must not block the removal of the package.
      /opt/contextindex/cli/contextindex service uninstall \
        || echo "contextindex: the service could not be removed; remove it by hand: systemctl disable --now contextindex; rm /etc/systemd/system/contextindex.service" >&2
    fi
    ;;
esac

exit 0
