#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Prints the release notes of one version from CHANGELOG.md (Keep a Changelog: "## [X.Y.Z] - YYYY-MM-DD" up to the next "## [").
# Fails when the section is missing or empty (every release needs written notes) or when its '### Highlights' are not its first section.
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
# The plain-language highlights lead the release (docs/RELEASING.md, "Release notes and highlights").
if printf '%s\n' "$NOTES" | grep -q '^### Highlights[[:space:]]*$' \
   && [ "$(printf '%s\n' "$NOTES" | grep -m1 '^### ' | sed -e 's/[[:space:]]*$//')" != "### Highlights" ]; then
  echo "error: the '### Highlights' of version $VERSION in $FILE must be its first section" >&2
  exit 1
fi
printf '%s\n' "$NOTES"
