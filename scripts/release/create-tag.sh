#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Creates the annotated release tag <tag> on <commit> through the GitHub API (gh, GH_TOKEN with contents: write), unless it exists.
# An existing tag is accepted only when it points at <commit>: release tags are never moved. Tags created with the workflow's
# GITHUB_TOKEN do not start other workflow runs (so the tag push trigger of release.yml does not fire a second time).
# Usage: GITHUB_REPOSITORY=owner/name scripts/release/create-tag.sh <tag> <commit> <message>
set -euo pipefail
TAG=${1:?tag}; COMMIT=${2:?commit}; MESSAGE=${3:?message}
REPO=${GITHUB_REPOSITORY:?GITHUB_REPOSITORY}
die() { echo "error: $*" >&2; exit 1; }
[[ "$COMMIT" =~ ^[0-9a-f]{40}$ ]] || die "invalid commit '$COMMIT'"
if REF=$(gh api "repos/$REPO/git/ref/tags/$TAG" --jq '.object.type + " " + .object.sha' 2>/dev/null); then
  TYPE=${REF%% *}; SHA=${REF#* }
  if [ "$TYPE" = "tag" ]; then SHA=$(gh api "repos/$REPO/git/tags/$SHA" --jq '.object.sha'); fi
  [ "$SHA" = "$COMMIT" ] || die "tag $TAG exists on $SHA, not on $COMMIT"
  echo "tag $TAG exists on $COMMIT"
  exit 0
fi
OBJECT=$(gh api "repos/$REPO/git/tags" -f tag="$TAG" -f message="$MESSAGE" -f object="$COMMIT" -f type=commit --jq '.sha')
gh api "repos/$REPO/git/refs" -f ref="refs/tags/$TAG" -f sha="$OBJECT" --silent
echo "tag $TAG created on $COMMIT"
