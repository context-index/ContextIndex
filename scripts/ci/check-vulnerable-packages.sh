#!/usr/bin/env bash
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
