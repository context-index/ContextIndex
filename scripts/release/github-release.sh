#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Publishes the GitHub release of an existing tag with every file of <directory> as an asset (gh, GH_TOKEN with contents: write).
# The release is first created as a draft and published only after all assets are uploaded, so nobody sees a half-uploaded release
# (and it works with immutable releases). A draft left behind by a failed run is replaced; a published release is never changed.
# The directory must hold SHA256SUMS.txt and its Sigstore bundle; before the draft is published its assets are downloaded again and
# must be exactly the files of the directory, each listed in SHA256SUMS.txt with a matching SHA-256 (scripts/release/check-checksums.py).
# Usage: scripts/release/github-release.sh <tag> <title> <notes-file> <prerelease:true|false> <latest:true|false> <directory>
set -euo pipefail
TAG=${1:?tag}; TITLE=${2:?title}; NOTES=${3:?notes file}; PRERELEASE=${4:?prerelease}; LATEST=${5:?latest}; DIR=${6:?directory}
die() { echo "error: $*" >&2; exit 1; }
[ -f "$NOTES" ] || die "notes file $NOTES not found"
compgen -G "$DIR/*" >/dev/null || die "no assets in $DIR"
CHECK="$(dirname "$0")/check-checksums.py"
PY=${PYTHON:-python3}
"$PY" "$CHECK" "$DIR" --signed >/dev/null || die "the assets in $DIR do not match SHA256SUMS.txt or are not signed (check-checksums.py)"
STATE=$(gh release view "$TAG" --json isDraft --jq '.isDraft' 2>/dev/null || echo none)
case "$STATE" in
  false) die "the GitHub release $TAG is published already; it is never changed" ;;
  true) echo "replacing the draft release $TAG of an earlier run"; gh release delete "$TAG" --yes ;;
esac
FLAGS=(--verify-tag --draft --title "$TITLE" --notes-file "$NOTES")
[ "$PRERELEASE" = "true" ] && FLAGS+=(--prerelease)
gh release create "$TAG" "$DIR"/* "${FLAGS[@]}"
# What is attached is what was checked and signed: download the draft's assets and compare before anyone can see the release.
ATTACHED=$(mktemp -d); trap 'rm -rf "$ATTACHED"' EXIT
gh release download "$TAG" --dir "$ATTACHED"
"$PY" "$CHECK" "$ATTACHED" --signed || die "the assets attached to the draft $TAG do not match SHA256SUMS.txt; the draft stays unpublished"
[ "$(cd "$DIR" && ls -A)" = "$(cd "$ATTACHED" && ls -A)" ] || die "the draft $TAG has other assets than $DIR; the draft stays unpublished"
for signed in SHA256SUMS.txt SHA256SUMS.txt.sigstore.json; do
  cmp -s "$DIR/$signed" "$ATTACHED/$signed" || die "$signed attached to the draft $TAG differs from the signed one; the draft stays unpublished"
done
# Only the highest stable version becomes the repository's "Latest release" (a hotfix of an older line does not).
if [ "$PRERELEASE" != "true" ] && [ "$LATEST" = "true" ]; then MAKE_LATEST=--latest; else MAKE_LATEST=--latest=false; fi
gh release edit "$TAG" --draft=false "$MAKE_LATEST"
echo "published the GitHub release $TAG"
