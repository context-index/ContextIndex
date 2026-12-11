#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Validates a release tag (vMAJOR.MINOR.PATCH[-PRERELEASE], SemVer 2.0.0, no build metadata) and prints
#   version=<X.Y.Z[-pre]> and prerelease=<true|false>   (GITHUB_OUTPUT format).
# Usage: scripts/release/validate-tag.sh v1.2.3
set -euo pipefail
TAG=${1:?usage: validate-tag.sh <tag>}
NUM='(0|[1-9][0-9]*)'
ID='(0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)'
if [[ ! "$TAG" =~ ^v$NUM\.$NUM\.$NUM(-$ID(\.$ID)*)?$ ]]; then
  echo "error: '$TAG' is not a release tag (vMAJOR.MINOR.PATCH or vMAJOR.MINOR.PATCH-PRERELEASE, SemVer 2.0.0)" >&2
  exit 1
fi
VERSION=${TAG#v}
if [[ "$VERSION" == *-* ]]; then PRERELEASE=true; else PRERELEASE=false; fi
echo "version=$VERSION"
echo "prerelease=$PRERELEASE"
