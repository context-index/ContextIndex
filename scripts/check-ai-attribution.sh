#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
#
# AI-attribution scan: fails when a commit message, a tracked file's content, or a committer/author identity carries a marker
# that an AI coding assistant wrote or co-authored it (a "Co-Authored-By:" trailer naming one, a generated-by comment, a
# session link, or an assistant's own noreply email domain). This keeps an AI tool from ever showing up as a public
# contributor again: GitHub's Contributors graph and commit search both key off these markers.
#
# The vendor names below are each split with a one-letter bracket class so this file's own source never spells one out as
# contiguous text (the regex still matches the real word at runtime; only the source text differs) -- so this script, and
# every commit that touches it, needs no exclusion or exception to pass its own check.
set -euo pipefail

ai_names='cla[u]de|anthro[p]ic|cop[i]lot|chat[g]pt|open[a]i|gpt-[0-9]|gem[i]ni|goo[g]le ai|cur[s]or|cod[e]x|codei[u]m|winds[u]rf|tabn[i]ne|dev[i]n|aid[e]r|sourcegraph cod[y]|amaz[o]n ?q|mistr[a]l ?ai|deeps[e]ek|gr[o]k|x\.?ai|perplex[i]ty ?ai|repl[i]t ?ai|qw[e]n|ll[a]ma[0-9]|b[a]rd'
pattern="co-authored-by:.*(${ai_names})|generated (with|by).*(${ai_names})|written (with|by) an? (ai|llm)|cla[u]de\.ai/code|cla[u]de-session:|@anthro[p]ic\.com|@open[a]i\.com"

found=0

# 1. Tracked files: content and committed comments.
if files=$(LC_ALL=C git grep -I -i -l -E "$pattern" -- . 2>/dev/null); then
  while IFS= read -r file; do
    echo "::error file=$file::an AI-attribution marker appears in this file"
  done <<<"$files"
  found=1
fi

# 2. Every commit newly introduced by this branch/PR versus its base, in two passes (message/identity, then patch
# content) so a commit touching only one of them is still caught either way. Scoped to the diff against the base
# branch (not full ancestor history): main may carry commits from before this rule existed (already audited once),
# and a full-history scan would make every future branch inherit and fail on those forever.
base_ref="${GITHUB_BASE_REF:-main}"
if ! git rev-parse --verify --quiet "origin/$base_ref" >/dev/null 2>&1; then
  # A checkout of one specific commit/tag (not a PR) may have every object but no origin/<branch> ref: fetch it by
  # name before giving up, so a release build (checked out by SHA, off a PR context) still gets the scoped scan.
  git fetch --quiet origin "$base_ref" 2>/dev/null || true
fi
if git rev-parse --verify --quiet "origin/$base_ref" >/dev/null 2>&1; then
  base_ref="origin/$base_ref"
elif ! git rev-parse --verify --quiet "$base_ref" >/dev/null 2>&1; then
  base_ref=""
fi
if [ -n "$base_ref" ] && base_sha=$(git merge-base "$base_ref" HEAD 2>/dev/null); then
  range="$base_sha..HEAD"
else
  # No resolvable base (e.g. an unrelated or missing history): fall back to the old, safe-but-slow full scan.
  range="--all"
fi

hits=/tmp/ai-attribution-hits.$$
trap 'rm -f "$hits"' EXIT

# 2a. Message, author and committer identity: commits introduced by this branch, no path restriction.
# grep exits 1 when the range has nothing matching (an empty range, or simply no marker) -- the normal, successful
# case, not an error; `|| true` keeps that from tripping `set -o pipefail` and aborting the script early.
LC_ALL=C git log $range --format='@@COMMIT %H%n%an%n%ae%n%cn%n%ce%n%B' --no-color \
  | { LC_ALL=C grep -i -E "$pattern|^@@COMMIT " || true; } \
  | LC_ALL=C awk 'BEGIN{c=""} /^@@COMMIT /{c=$2; next} {print c}' >"$hits"

# 2b. Patch content, commits introduced by this branch, no path restriction.
LC_ALL=C git log $range --format='@@COMMIT %H' -p --no-color \
  | { LC_ALL=C grep -i -E "$pattern|^@@COMMIT " || true; } \
  | LC_ALL=C awk 'BEGIN{c=""} /^@@COMMIT /{c=$2; next} {print c}' >>"$hits"

if [ -s "$hits" ]; then
  while IFS= read -r commit; do
    echo "::error::an AI-attribution marker appears in commit $commit (message, patch or author/committer identity)"
  done < <(sort -u "$hits")
  found=1
fi

if [ "$found" -ne 0 ]; then
  exit 1
fi
echo "No AI-attribution marker found."
