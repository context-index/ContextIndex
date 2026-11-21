#!/usr/bin/env bash
# Plans one run of the release pipeline (.github/workflows/release.yml, docs/RELEASING.md) from Git facts only: no network, nothing
# is changed. Prints GITHUB_OUTPUT lines; fails with a reason when the request breaks the release rules.
#
# Usage:
#   scripts/release/plan.sh prerelease <version|tag> [branch] [commit]
#       A beta/release candidate vX.Y.Z-PRE of a commit on <branch> (default: the head of the branch). Stable versions are refused:
#       they are published only by promoting a beta. An existing tag is reused when it points at that commit (re-run, or the tag
#       was pushed by a maintainer).
#   scripts/release/plan.sh promote <beta-tag> [branch]
#       The stable vX.Y.Z of the SAME commit as the existing prerelease tag <beta-tag>.
#
# <branch> is "main" or "release/X.Y" (hotfixes; X.Y must be the version's MAJOR.MINOR). Empty: main if it contains the commit,
# otherwise release/X.Y. The commit must be on that branch (an ancestor of its head).
# Branch heads are read from "$RELEASE_REMOTE/<branch>" (default remote "origin"; RELEASE_REMOTE= uses local branches).
set -euo pipefail
MODE=${1:?usage: plan.sh prerelease|promote <version|tag> [branch] [commit]}
REQUEST=${2:?version or tag}
BRANCH=${3:-}
COMMIT_ARG=${4:-}
REMOTE=${RELEASE_REMOTE-origin}
HERE=$(cd "$(dirname "$0")" && pwd)
die() { echo "error: $*" >&2; exit 1; }

branch_ref() { if [ -n "$REMOTE" ]; then echo "$REMOTE/$1"; else echo "$1"; fi; }
ref_exists() { git rev-parse -q --verify "$1^{commit}" >/dev/null; }
tag_commit() { git rev-parse -q --verify "refs/tags/$1^{commit}" 2>/dev/null || true; }

# The tag decides the version (validate-tag.sh: SemVer 2.0.0, no build metadata).
TAG="v${REQUEST#v}"
eval "$("$HERE/validate-tag.sh" "$TAG" | sed -e 's/^version=/VERSION=/' -e 's/^prerelease=/PRERELEASE=/')"
CORE=${VERSION%%-*}
MINOR_LINE=$(echo "$CORE" | cut -d. -f1,2)

case "$MODE" in
  prerelease)
    [ "$PRERELEASE" = "true" ] || die "$TAG is a stable version: stable releases are published only by promoting a beta (action 'promote')"
    ;;
  promote)
    [ "$PRERELEASE" = "true" ] || die "$TAG is not a prerelease tag: promote takes the beta to publish as stable, e.g. v$CORE-beta.1"
    ;;
  *) die "unknown mode '$MODE' (prerelease or promote)" ;;
esac

# The commit of the release.
EXISTING=$(tag_commit "$TAG")
if [ "$MODE" = "promote" ]; then
  [ -n "$EXISTING" ] || die "the beta tag $TAG does not exist"
  COMMIT=$EXISTING
elif [ -n "$EXISTING" ]; then
  if [ -n "$COMMIT_ARG" ]; then
    WANTED=$(git rev-parse -q --verify "$COMMIT_ARG^{commit}" 2>/dev/null) || die "commit '$COMMIT_ARG' not found"
    [ "$WANTED" = "$EXISTING" ] || die "$TAG already exists on $EXISTING, not on $WANTED: tags are never moved (to continue the release of $TAG, run again with commit $EXISTING; otherwise choose the next number)"
  fi
  COMMIT=$EXISTING
elif [ -n "$COMMIT_ARG" ]; then
  COMMIT=$(git rev-parse -q --verify "$COMMIT_ARG^{commit}" 2>/dev/null) || die "commit '$COMMIT_ARG' not found"
else
  [ -n "$BRANCH" ] || die "no branch and no commit given"
  ref_exists "$(branch_ref "$BRANCH")" || die "branch $BRANCH not found"
  COMMIT=$(git rev-parse "$(branch_ref "$BRANCH")^{commit}")
fi

# The branch policy: main, or the maintenance branch release/X.Y of the version (hotfixes).
if [ -z "$BRANCH" ]; then
  for candidate in main "release/$MINOR_LINE"; do
    if ref_exists "$(branch_ref "$candidate")" && git merge-base --is-ancestor "$COMMIT" "$(branch_ref "$candidate")"; then BRANCH=$candidate; break; fi
  done
  [ -n "$BRANCH" ] || die "$COMMIT is neither on main nor on release/$MINOR_LINE"
fi
case "$BRANCH" in
  main) ;;
  release/*)
    [ "$BRANCH" = "release/$MINOR_LINE" ] || die "$TAG cannot be released from $BRANCH (version $VERSION belongs to release/$MINOR_LINE or main)"
    ;;
  *) die "releases are made from main or release/X.Y only, not from '$BRANCH'" ;;
esac
ref_exists "$(branch_ref "$BRANCH")" || die "branch $BRANCH not found"
git merge-base --is-ancestor "$COMMIT" "$(branch_ref "$BRANCH")" || die "$COMMIT is not on $BRANCH"

STABLE_TAG="v$CORE"
STABLE_COMMIT=$(tag_commit "$STABLE_TAG")
if [ "$MODE" = "prerelease" ]; then
  [ -z "$STABLE_COMMIT" ] || die "$STABLE_TAG is released already; a prerelease of it makes no sense (use the next version)"
  echo "action=prerelease"
  echo "tag=$TAG"
  echo "version=$VERSION"
  echo "prerelease=true"
  echo "commit=$COMMIT"
  echo "branch=$BRANCH"
  if [ -n "$EXISTING" ]; then echo "tag_state=exists"; else echo "tag_state=absent"; fi
  exit 0
fi

# promote: the stable tag must be new, or (a re-run after a failure) already on the same commit.
if [ -n "$STABLE_COMMIT" ] && [ "$STABLE_COMMIT" != "$COMMIT" ]; then
  die "$STABLE_TAG exists already on $STABLE_COMMIT, not on the commit of $TAG ($COMMIT)"
fi
# Moving image tags: latest only for the highest stable version, X.Y only for the highest X.Y.Z (a hotfix of an older line moves neither latest
# nor another line's X.Y).
stable_tags() { git tag -l 'v*' | grep -E '^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$' || true; }
HIGHEST=$( { stable_tags; echo "$STABLE_TAG"; } | sort -u -V | tail -n 1)
HIGHEST_MINOR=$( { stable_tags | grep "^v${MINOR_LINE}\." || true; echo "$STABLE_TAG"; } | sort -u -V | tail -n 1)
echo "action=promote"
echo "beta_tag=$TAG"
echo "beta_version=$VERSION"
echo "tag=$STABLE_TAG"
echo "version=$CORE"
echo "prerelease=false"
echo "commit=$COMMIT"
echo "branch=$BRANCH"
if [ -n "$STABLE_COMMIT" ]; then echo "tag_state=exists"; else echo "tag_state=absent"; fi
if [ "$HIGHEST" = "$STABLE_TAG" ]; then echo "latest=true"; else echo "latest=false"; fi
if [ "$HIGHEST_MINOR" = "$STABLE_TAG" ]; then echo "minor_latest=true"; else echo "minor_latest=false"; fi
echo "minor=$MINOR_LINE"
