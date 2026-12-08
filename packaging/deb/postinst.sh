#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# postinst of the contextindex .deb (scripts/release/package-deb.sh): registers the web host as the systemd service contextindex.service.
# First installation (no unit yet): "contextindex service install" creates the system user contextindex, the unit in /etc/systemd/system
# and the data directory /var/lib/contextindex, enables and starts the service. Upgrade or reinstall (the unit exists): the service
# restarts on the new files if it was running; a service stopped or disabled by the administrator stays so.
set -e

UNIT=/etc/systemd/system/contextindex.service

case "$1" in
  configure)
    if [ ! -d /run/systemd/system ]; then
      echo "contextindex: systemd is not running; the service was not installed. Start the web host with /opt/contextindex/web/ContextIndex.Web" \
           "or install the service later: sudo contextindex service install"
    elif [ -f "$UNIT" ]; then
      systemctl daemon-reload || true
      systemctl try-restart contextindex.service || echo "contextindex: the service did not restart; see: journalctl -u contextindex" >&2
    else
      # A failed start must not leave the package half-configured: the files are installed, the service can be fixed and started later.
      /opt/contextindex/cli/contextindex service install --web /opt/contextindex/web/ContextIndex.Web \
        || echo "contextindex: the service was not installed or did not start; see: contextindex service status; journalctl -u contextindex" >&2
    fi
    ;;
esac

exit 0
