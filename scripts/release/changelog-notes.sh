#!/usr/bin/env bash
# Prints the release notes of one version from CHANGELOG.md (Keep a Changelog: "## [X.Y.Z] - YYYY-MM-DD" up to the next "## [").
# Fails when the section is missing or empty: every release needs written notes.
# Usage: scripts/release/changelog-notes.sh 1.2.3 [CHANGELOG.md]
set -euo pipefail
VERSION=${1:?usage: changelog-notes.sh <version> [changelog]}
FILE=${2:-CHANGELOG.md}
NOTES=$(awk -v v="$VERSION" '
  BEGIN { found = 0 }
  /^## \[/ { if (found) exit; if (index($0, "## [" v "]") == 1) { found = 1; next } }
  found { print }
' "$FILE" | sed -e 's/\r$//')
if [ -z "$(printf '%s' "$NOTES" | tr -d '[:space:]')" ]; then
  echo "error: $FILE has no notes for version $VERSION (add a '## [$VERSION] - <date>' section)" >&2
  exit 1
fi
printf '%s\n' "$NOTES"
