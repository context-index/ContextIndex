#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Fails when a direct or transitive NuGet dependency has a known vulnerability of severity High or Critical (NuGet advisory
# database through the configured sources); lower severities are listed as warnings. Restore also audits (NuGetAudit), but this
# step makes the result explicit and blocks releases.
# Usage: scripts/ci/check-vulnerable-packages.sh [solution]
set -euo pipefail
SOLUTION=${1:-ContextIndex.sln}
REPORT=$(mktemp)
trap 'rm -f "$REPORT"' EXIT
dotnet restore "$SOLUTION" >/dev/null
dotnet list "$SOLUTION" package --vulnerable --include-transitive --format json > "$REPORT"
python3 "$(dirname "$0")/vulnerable-packages.py" "$REPORT"
