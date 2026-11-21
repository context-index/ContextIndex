#!/usr/bin/env bash
# Publishes the GitHub release of an existing tag with every file of <directory> as an asset (gh, GH_TOKEN with contents: write).
# The release is first created as a draft and published only after all assets are uploaded, so nobody sees a half-uploaded release
# (and it works with immutable releases). A draft left behind by a failed run is replaced; a published release is never changed.
# Usage: scripts/release/github-release.sh <tag> <title> <notes-file> <prerelease:true|false> <latest:true|false> <directory>
set -euo pipefail
TAG=${1:?tag}; TITLE=${2:?title}; NOTES=${3:?notes file}; PRERELEASE=${4:?prerelease}; LATEST=${5:?latest}; DIR=${6:?directory}
die() { echo "error: $*" >&2; exit 1; }
[ -f "$NOTES" ] || die "notes file $NOTES not found"
compgen -G "$DIR/*" >/dev/null || die "no assets in $DIR"
STATE=$(gh release view "$TAG" --json isDraft --jq '.isDraft' 2>/dev/null || echo none)
case "$STATE" in
  false) die "the GitHub release $TAG is published already; it is never changed" ;;
  true) echo "replacing the draft release $TAG of an earlier run"; gh release delete "$TAG" --yes ;;
esac
FLAGS=(--verify-tag --draft --title "$TITLE" --notes-file "$NOTES")
[ "$PRERELEASE" = "true" ] && FLAGS+=(--prerelease)
gh release create "$TAG" "$DIR"/* "${FLAGS[@]}"
# Only the highest stable version becomes the repository's "Latest release" (a hotfix of an older line does not).
if [ "$PRERELEASE" != "true" ] && [ "$LATEST" = "true" ]; then MAKE_LATEST=--latest; else MAKE_LATEST=--latest=false; fi
gh release edit "$TAG" --draft=false "$MAKE_LATEST"
echo "published the GitHub release $TAG"
