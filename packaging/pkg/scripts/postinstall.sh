#!/bin/bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Package postinstall (scripts/release/package-pkg.sh; runs as root after the payload is in /usr/local/contextindex): puts the CLI on
# the PATH and registers and starts the launchd service of the installed version with its default data directory. A failure fails the
# installation (its output is in /var/log/install.log) instead of leaving a package that looks installed without a service.
set -eu
PREFIX=/usr/local/contextindex
mkdir -p /usr/local/bin
ln -sfn "$PREFIX/cli/contextindex" /usr/local/bin/contextindex
"$PREFIX/cli/contextindex" service install --web "$PREFIX/web/ContextIndex.Web"
