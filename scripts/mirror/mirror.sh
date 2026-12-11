#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Backup mirror of a Git repository (scripts/mirror/README.md). Mirrors all branches and tags (never refs/pull), and saves every
# ref it is about to rewrite or delete as a dated backup ref on the mirror before it touches it.
#
#   mirror.sh sync    <source-url> <mirror-url> <report-dir>   exit 0 in sync, 3 in sync after a rewrite/deletion (alert), 1 failed
#   mirror.sh verify  <source-url> <mirror-url> <report-dir>   fresh clones of both; exit 0 equal, 3 drift, 1 failed
#   mirror.sh publish <mirror-url> <folder> <path>             commits <folder> as <path> on the mirror's branch mirror-export
#   mirror.sh restore <mirror-url> <empty-target-url>          pushes the mirrored branches and tags into an empty repository
#
# Environment: SOURCE_TOKEN, MIRROR_TOKEN (HTTPS password, optional: without them git uses its own credentials), MIRROR_WORK (scratch
# folder, kept between calls to fetch the source once), MIRROR_REQUIRED_BRANCH (default main), MIRROR_VERBOSE=1 (print ref names).
# Ref names and commit ids go into the report files only: the logs of a public repository are public.
set -euo pipefail
export GIT_TERMINAL_PROMPT=0 LC_ALL=C

EXPORT_BRANCH=mirror-export
ZERO=""

fail() { echo "ERROR: $*" >&2; exit 1; }
say() { echo "mirror: $*"; }

# git with the token of one side, handed over by a credential helper (never in the command line or the URL).
git_as() {
  local token=$1; shift
  if [ -n "$token" ]; then
    GIT_MIRROR_PASSWORD="$token" git -c credential.helper= \
      -c 'credential.helper=!f() { test "$1" = get && printf "username=x-access-token\npassword=%s\n" "$GIT_MIRROR_PASSWORD"; }; f' "$@"
  else
    git "$@"
  fi
}
src_git() { git_as "${SOURCE_TOKEN:-}" "$@"; }
dst_git() { git_as "${MIRROR_TOKEN:-}" "$@"; }

# Refs that only exist on a mirror.
reserved() { case "$1" in "refs/heads/$EXPORT_BRANCH" | refs/tags/backup/* | refs/backup/*) return 0 ;; *) return 1 ;; esac; }

# "<sha> <ref>" lines of the branches and tags of a remote, without the mirror-only refs.
list_remote() { # side url
  local out
  out=$("${1}_git" ls-remote --refs "$2" 'refs/heads/*' 'refs/tags/*') || return 1
  printf '%s\n' "$out" | while read -r sha ref; do
    [ -n "$sha" ] || continue
    reserved "$ref" || echo "$sha $ref"
  done | sort -k2
}

# A git failure without the ref names: the reason lines only. The complete output stays in the report.
git_error() { # log
  grep -E '^(fatal|error):' "$1" | sed -E "s/'refs\/[^']*'/'<ref>'/g" | head -5 >&2 || true
  sed -nE 's/^ *! \[(remote )?rejected\].*\((.*)\)$/rejected: \2/p' "$1" | sort | uniq -c | head -5 >&2 || true
}

cmd_sync() {
  local source=$1 mirror=$2 report=$3
  mkdir -p "$report"
  local work=${MIRROR_WORK:-}
  [ -n "$work" ] || work=$(mktemp -d)
  local repo="$work/source.git" log="$report/git.log"
  : > "$log"
  [ -d "$repo" ] || git init --quiet --bare "$repo"

  list_remote src "$source" > "$report/source.refs" || fail "cannot list the source"
  local required=${MIRROR_REQUIRED_BRANCH:-main}
  # An empty or half-broken source must never empty the mirror.
  grep -q " refs/heads/$required\$" "$report/source.refs" || fail "the source has no branch '$required': nothing is changed"
  local all
  all=$(src_git ls-remote --refs "$source" 'refs/heads/*' 'refs/tags/*') || fail "cannot list the source"
  if printf '%s\n' "$all" | while read -r _ ref; do [ -n "$ref" ] && reserved "$ref" && echo "$ref"; done | grep -q .; then
    fail "the source uses a name reserved for the mirror (branch $EXPORT_BRANCH or tags backup/*)"
  fi
  src_git -C "$repo" fetch --quiet --prune --no-tags "$source" '+refs/heads/*:refs/source/heads/*' '+refs/tags/*:refs/source/tags/*' \
    > "$log" 2>&1 || { git_error "$log"; fail "cannot fetch the source"; }
  # What was fetched is what gets mirrored (the source may have moved since it was listed).
  git -C "$repo" for-each-ref --format='%(objectname) %(refname)' refs/source/ | sed 's| refs/source/| refs/|' | sort -k2 > "$report/source.refs"
  grep -q " refs/heads/$required\$" "$report/source.refs" || fail "the source has no branch '$required': nothing is changed"

  list_remote dst "$mirror" > "$report/mirror.refs" || fail "cannot list the mirror"
  # The mirror's objects are needed to compare histories and to name them in backup refs.
  dst_git -C "$repo" fetch --quiet --prune --no-tags "$mirror" '+refs/heads/*:refs/mirror/heads/*' '+refs/tags/*:refs/mirror/tags/*' \
    >> "$log" 2>&1 || { git_error "$log"; fail "cannot fetch the mirror"; }

  local -A new=() old=()
  local sha ref
  while read -r sha ref; do new[$ref]=$sha; done < "$report/source.refs"
  while read -r sha ref; do old[$ref]=$sha; done < "$report/mirror.refs"

  # Dependabot rebases and deletes its own branches all the time: those are applied without backup refs and without an alert.
  local created=() updated=() rewritten=() deleted=() rebased=() dropped=() lost=0 merged=0
  : > "$report/changes.txt"
  for ref in "${!new[@]}"; do
    if [ -z "${old[$ref]:-}" ]; then
      created+=("$ref")
    elif [ "${old[$ref]}" != "${new[$ref]}" ]; then
      if [[ $ref == refs/heads/* ]] && git -C "$repo" merge-base --is-ancestor "${old[$ref]}" "${new[$ref]}" 2>/dev/null; then
        updated+=("$ref")
      elif [[ $ref == refs/heads/dependabot/* ]]; then
        rebased+=("$ref")
      else
        rewritten+=("$ref")
        echo "rewritten $ref ${old[$ref]} -> ${new[$ref]}" >> "$report/changes.txt"
      fi
    fi
  done
  for ref in "${!old[@]}"; do
    [ -z "${new[$ref]:-}" ] || continue
    if [[ $ref == refs/heads/dependabot/* ]]; then dropped+=("$ref"); continue; fi
    deleted+=("$ref")
    if [ -n "$(git -C "$repo" for-each-ref --count=1 --contains "${old[$ref]}" refs/source/ 2>/dev/null)" ]; then
      echo "deleted $ref ${old[$ref]} (its commits are still on another ref)" >> "$report/changes.txt"
      # A deleted branch whose commits another ref still holds (a merged pull request branch): backup refs, no alert.
      if [[ $ref == refs/heads/* ]]; then merged=$((merged + 1)); fi
    else
      lost=$((lost + 1))
      echo "deleted $ref ${old[$ref]} (its commits are on no other ref)" >> "$report/changes.txt"
    fi
  done
  sort -o "$report/changes.txt" "$report/changes.txt"

  # 1. Backup refs for everything that is about to be rewritten or deleted. Without them nothing destructive happens.
  local destructive=("${rewritten[@]}" "${deleted[@]}") prefix=""
  if [ ${#destructive[@]} -gt 0 ]; then
    local stamp
    stamp="$(date -u +%Y-%m-%d)/$(date -u +%H%M%SZ)-${GITHUB_RUN_ID:-$$}"
    # refs/backup/ is invisible in the web pages and in normal clones. A host that refuses the namespace gets tags instead.
    local candidate specs=()
    for candidate in "refs/backup/$stamp" "refs/tags/backup/$stamp"; do
      specs=()
      for ref in "${destructive[@]}"; do specs+=("${old[$ref]}:$candidate/${ref#refs/}"); done
      if push_batches "$repo" "$mirror" "$log" "${specs[@]}"; then prefix=$candidate; break; fi
    done
    [ -n "$prefix" ] || { git_error "$log"; fail "the backup refs could not be saved: the mirror is left unchanged"; }
    local saved
    saved=$(dst_git ls-remote --refs "$mirror" "$prefix/*" | wc -l)
    [ "$saved" -eq ${#destructive[@]} ] || fail "the mirror lists $saved of ${#destructive[@]} backup refs: the mirror is left unchanged"
    echo "backup refs under $prefix/" >> "$report/changes.txt"
  fi

  # 2. Apply. Every push carries a lease on the value that was compared (and backed up) above.
  local failed=0 args=()
  # The required branch first: a new mirror takes the first branch it receives as its default branch.
  ref="refs/heads/$required"
  if [ "${new[$ref]:-}" != "${old[$ref]:-}" ]; then
    push_batches "$repo" "$mirror" "$log" "--force-with-lease=$ref:${old[$ref]:-$ZERO}" "${new[$ref]}:$ref" || failed=1
  fi
  # Deletions next: a deleted branch "a" would block a new branch "a/b".
  args=()
  for ref in "${deleted[@]}" "${dropped[@]}"; do args+=("--force-with-lease=$ref:${old[$ref]}" ":$ref"); done
  [ ${#args[@]} -eq 0 ] || push_batches "$repo" "$mirror" "$log" "${args[@]}" || failed=1
  args=()
  for ref in "${created[@]}" "${updated[@]}" "${rewritten[@]}" "${rebased[@]}"; do
    [ "$ref" != "refs/heads/$required" ] || continue
    args+=("--force-with-lease=$ref:${old[$ref]:-$ZERO}" "${new[$ref]}:$ref")
  done
  [ ${#args[@]} -eq 0 ] || push_batches "$repo" "$mirror" "$log" "${args[@]}" || failed=1
  # A refused push is judged by the result: a run beside this one may already have brought the mirror to the same state.
  [ $failed -eq 0 ] || git_error "$log"

  # 3. The mirror must now list exactly what was fetched from the source.
  list_remote dst "$mirror" > "$report/mirror.refs" || fail "cannot list the mirror"
  if ! cmp -s "$report/source.refs" "$report/mirror.refs"; then
    diff "$report/source.refs" "$report/mirror.refs" > "$report/difference.txt" || true
    fail "the mirror differs from the source after the push ($(grep -c '^[<>]' "$report/difference.txt") lines)"
  fi

  echo "refs=${#new[@]} created=${#created[@]} updated=${#updated[@]} rewritten=${#rewritten[@]} deleted=${#deleted[@]} deleted_with_lost_commits=$lost dependabot=$((${#rebased[@]} + ${#dropped[@]}))" \
    | tee "$report/counts.txt" | sed 's/^/mirror: /'
  [ "${MIRROR_VERBOSE:-}" != 1 ] || cat "$report/changes.txt"
  [ $((${#destructive[@]} - merged)) -eq 0 ] || return 3
}

# Pushes the given leases and refspecs in batches (a command line has a limit); a lease stays in the batch of its refspec.
push_batches() { # repo url log args...
  local repo=$1 url=$2 log=$3; shift 3
  local batch=() specs=0 status=0 arg
  for arg in "$@"; do
    batch+=("$arg")
    case "$arg" in --*) continue ;; esac
    specs=$((specs + 1))
    if [ $specs -ge 40 ]; then
      dst_git -C "$repo" push --porcelain "$url" "${batch[@]}" >> "$log" 2>&1 || status=1
      batch=(); specs=0
    fi
  done
  if [ $specs -gt 0 ]; then dst_git -C "$repo" push --porcelain "$url" "${batch[@]}" >> "$log" 2>&1 || status=1; fi
  return $status
}

cmd_verify() {
  local source=$1 mirror=$2 report=$3
  mkdir -p "$report"
  local temp attempt
  temp=$(mktemp -d)
  # shellcheck disable=SC2064
  trap "rm -rf '$temp'" EXIT
  for attempt in 1 2; do
    rm -rf "$temp/source.git" "$temp/mirror.git"
    src_git clone --quiet --mirror "$source" "$temp/source.git" > "$report/git.log" 2>&1 || { git_error "$report/git.log"; fail "cannot clone the source"; }
    dst_git clone --quiet --mirror "$mirror" "$temp/mirror.git" > "$report/git.log" 2>&1 || { git_error "$report/git.log"; fail "cannot clone the mirror"; }
    local side
    for side in source mirror; do
      git -C "$temp/$side.git" for-each-ref --format='%(objectname) %(refname)' refs/heads/ refs/tags/ | while read -r sha ref; do
        reserved "$ref" || echo "$sha $ref"
      done | sort -k2 > "$report/$side.refs"
      cut -d' ' -f1 "$report/$side.refs" | git -C "$temp/$side.git" rev-list --count --stdin > "$report/$side.commits"
    done
    git -C "$temp/mirror.git" fsck --connectivity-only --no-progress > "$report/fsck.log" 2>&1 || fail "git fsck of the mirror clone failed"
    if cmp -s "$report/source.refs" "$report/mirror.refs" && cmp -s "$report/source.commits" "$report/mirror.commits"; then
      say "verified: $(wc -l < "$report/mirror.refs") refs and $(cat "$report/mirror.commits") commits are equal;" \
        "$(git -C "$temp/mirror.git" for-each-ref refs/backup/ refs/tags/backup/ | wc -l) backup refs"
      return 0
    fi
    # A push during the check: look again once.
    list_remote src "$source" > "$report/source.now" || fail "cannot list the source"
    cmp -s "$report/source.now" "$report/source.refs" && break
  done
  diff "$report/source.refs" "$report/mirror.refs" > "$report/difference.txt" || true
  {
    echo "drift: source $(wc -l < "$report/source.refs") refs, $(cat "$report/source.commits") commits; mirror $(wc -l < "$report/mirror.refs") refs, $(cat "$report/mirror.commits") commits"
    cat "$report/difference.txt"
  } > "$report/changes.txt"
  head -1 "$report/changes.txt" | sed 's/^/mirror: /'
  return 3
}

cmd_publish() {
  local mirror=$1 folder=$2 path=$3
  [ -d "$folder" ] || fail "no folder $folder"
  case "$path" in "" | /* | *..*) fail "invalid path '$path'" ;; esac
  local temp attempt
  temp=$(mktemp -d)
  # shellcheck disable=SC2064
  trap "rm -rf '$temp'" EXIT
  for attempt in 1 2 3; do
    rm -rf "$temp/branch"
    git init --quiet "$temp/branch"
    git -C "$temp/branch" config core.autocrlf false
    git -C "$temp/branch" symbolic-ref HEAD "refs/heads/$EXPORT_BRANCH"
    local found
    found=$(dst_git ls-remote --refs "$mirror" "refs/heads/$EXPORT_BRANCH") || fail "cannot list the mirror"
    if [ -n "$found" ]; then
      dst_git -C "$temp/branch" fetch --quiet --depth 1 "$mirror" "refs/heads/$EXPORT_BRANCH" || fail "cannot fetch $EXPORT_BRANCH"
      git -C "$temp/branch" reset --quiet --hard FETCH_HEAD
    fi
    rm -rf "${temp:?}/branch/$path"
    mkdir -p "$temp/branch/$(dirname "$path")"
    cp -R "$folder" "$temp/branch/$path"
    git -C "$temp/branch" add -A
    if git -C "$temp/branch" diff --cached --quiet; then say "$path: unchanged"; return 0; fi
    git -C "$temp/branch" -c user.name="ContextIndex mirror" -c user.email="mirror@users.noreply.github.com" -c commit.gpgsign=false \
      -c core.hooksPath=/dev/null commit --quiet -m "$path $(date -u +%Y-%m-%dT%H:%M:%SZ)"
    # Never forced: the history of this branch is part of the backup.
    if dst_git -C "$temp/branch" push --quiet "$mirror" "HEAD:refs/heads/$EXPORT_BRANCH" > "$temp/push.log" 2>&1; then
      say "$path: published"; return 0
    fi
  done
  git_error "$temp/push.log"
  fail "cannot push $EXPORT_BRANCH"
}

cmd_restore() {
  local mirror=$1 target=$2
  local temp existing
  temp=$(mktemp -d)
  # shellcheck disable=SC2064
  trap "rm -rf '$temp'" EXIT
  existing=$(src_git ls-remote --refs "$target") || fail "cannot list the target (SOURCE_TOKEN is its password)"
  [ -z "$existing" ] || fail "the target is not empty: restore into a new repository"
  dst_git clone --quiet --mirror "$mirror" "$temp/mirror.git" || fail "cannot clone the mirror"
  local specs=() ref
  while read -r ref; do reserved "$ref" || specs+=("$ref:$ref"); done \
    < <(git -C "$temp/mirror.git" for-each-ref --format='%(refname)' refs/heads/ refs/tags/)
  local required=${MIRROR_REQUIRED_BRANCH:-main}
  src_git -C "$temp/mirror.git" push --quiet "$target" "refs/heads/$required:refs/heads/$required" || fail "cannot push $required"
  src_git -C "$temp/mirror.git" push --quiet "$target" "${specs[@]}" || fail "cannot push the refs"
  say "restored ${#specs[@]} branches and tags"
}

command=${1:-}
[ $# -gt 0 ] && shift
case "$command" in
  sync) [ $# -eq 3 ] || fail "usage: mirror.sh sync <source> <mirror> <report-dir>"; cmd_sync "$@" ;;
  verify) [ $# -eq 3 ] || fail "usage: mirror.sh verify <source> <mirror> <report-dir>"; cmd_verify "$@" ;;
  publish) [ $# -eq 3 ] || fail "usage: mirror.sh publish <mirror> <folder> <path>"; cmd_publish "$@" ;;
  restore) [ $# -eq 2 ] || fail "usage: mirror.sh restore <mirror> <empty-target>"; cmd_restore "$@" ;;
  *) fail "usage: mirror.sh sync|verify|publish|restore ..." ;;
esac
